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
    public sealed class DotLottieEmbeddedPlaybackTests
    {
        [OneTimeTearDown]
        public void DeleteGeneratedGoldenFixture()
        {
            GoldenTestAsset.DeleteGeneratedFixture();
        }

        [UnityTest]
        public IEnumerator TypedInputTransitionEmitsPinnedSynchronousOrder()
        {
            LottieAsset motion = CreateMotion("ordered");
            LottieAnimatorParameter input = NumericInput("go", 0d);
            LottieAnimatorState idle = PlaybackState(
                "idle",
                motion,
                false,
                0,
                false,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(),
                new[] { CustomEventAction("exitAction") });
            LottieAnimatorState active = PlaybackState(
                "active",
                motion,
                false,
                0,
                false,
                LottieAnimatorPlaybackMode.Forward,
                new[] { CustomEventAction("entryAction") },
                Array.Empty<LottieAnimatorAction>());
            LottieAnimatorTransition transition = NumericTransition(
                "idle",
                "active",
                "go",
                LottieAnimatorComparison.GreaterThan,
                0d);
            LottieAnimatorController controller = Controller(
                "ordered-machine",
                "idle",
                new[] { idle, active },
                new[] { input },
                new[] { transition });
            var events = new List<string>();
            LottieRenderer renderer = CreateRenderer(controller, "ordered renderer", false);
            try
            {
                renderer.StateMachineInputChanged += _ => events.Add("input");
                renderer.StateMachineTransitioned += _ => events.Add("transition");
                renderer.StateMachineStateExited += _ => events.Add("exit");
                renderer.StateMachineStateEntered += _ => events.Add("enter");
                renderer.StateMachineCustomEvent += value => events.Add(value);

                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.CurrentStateName, Is.EqualTo("idle"));
                events.Clear();

                Assert.That(renderer.SetNumericInput("go", 1d), Is.True);
                Assert.That(renderer.CurrentStateName, Is.EqualTo("active"));
                Assert.That(
                    events,
                    Is.EqualTo(new[]
                    {
                        "input", "transition", "exitAction", "exit", "enter", "entryAction"
                    }));
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator FiniteForwardAndBounceLoopsEmitCoarseCompletionOrderAndSeekIsSilent()
        {
            LottieAsset motion = CreateMotion("loops");
            foreach (LottieAnimatorPlaybackMode mode in new[]
                     {
                         LottieAnimatorPlaybackMode.Forward,
                         LottieAnimatorPlaybackMode.Bounce,
                         LottieAnimatorPlaybackMode.ReverseBounce
                     })
            {
                int loopCount = mode == LottieAnimatorPlaybackMode.Forward ? 2 : 1;
                LottieAnimatorState state = PlaybackState(
                    "looping",
                    motion,
                    true,
                    loopCount,
                    true,
                    mode,
                    Array.Empty<LottieAnimatorAction>(),
                    Array.Empty<LottieAnimatorAction>());
                var interactions = new[]
                {
                    CompletionInteraction(
                        LottieAnimatorInteractionType.OnLoopComplete,
                        "looping",
                        "loop"),
                    CompletionInteraction(
                        LottieAnimatorInteractionType.OnComplete,
                        "looping",
                        "complete")
                };
                LottieAnimatorController controller = Controller(
                    "loop-" + mode,
                    "looping",
                    new[] { state },
                    Array.Empty<LottieAnimatorParameter>(),
                    Array.Empty<LottieAnimatorTransition>(),
                    interactions);
                LottieRenderer renderer = CreateRenderer(
                    controller,
                    "loop renderer " + mode,
                    false);
                var events = new List<string>();
                try
                {
                    renderer.StateMachineCustomEvent += events.Add;
                    Assert.That(renderer.StartStateMachine(), Is.True);

                    renderer.SeekNormalized(0.5f);
                    Assert.That(events, Is.Empty);
                    renderer.SeekNormalized(DotLottieInitialNormalized(mode));
                    float delta = mode == LottieAnimatorPlaybackMode.Forward ? 2.1f : 2.1f;
                    renderer.Advance(delta);

                    Assert.That(events, Is.EqualTo(
                        mode == LottieAnimatorPlaybackMode.Forward
                            ? new[] { "loop", "loop", "complete" }
                            : new[] { "loop", "complete" }));
                    Assert.That(renderer.IsPlaying, Is.False);
                    Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Running));
                }
                finally
                {
                    Destroy(renderer, controller);
                }
            }
            Object.Destroy(motion);
            yield return null;
        }

        [UnityTest]
        public IEnumerator InfiniteAndNonLoopingCompletionSemanticsAreDistinct()
        {
            LottieAsset motion = CreateMotion("completion-shapes");
            LottieAnimatorState infinite = PlaybackState(
                "infinite", motion, true, 0, true, LottieAnimatorPlaybackMode.Reverse,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState once = PlaybackState(
                "once", motion, false, 0, true, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            var interactions = new[]
            {
                CompletionInteraction(
                    LottieAnimatorInteractionType.OnLoopComplete,
                    "infinite",
                    "loop"),
                CompletionInteraction(
                    LottieAnimatorInteractionType.OnComplete,
                    "infinite",
                    "unexpected"),
                CompletionInteraction(
                    LottieAnimatorInteractionType.OnComplete,
                    "once",
                    "once")
            };
            LottieAnimatorController controller = Controller(
                "completion-machine",
                "infinite",
                new[] { infinite, once },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>(),
                interactions);
            LottieRenderer renderer = CreateRenderer(controller, "completion renderer", false);
            var events = new List<string>();
            try
            {
                renderer.StateMachineCustomEvent += events.Add;
                Assert.That(renderer.StartStateMachine(), Is.True);
                renderer.Advance(3.1f);
                Assert.That(events, Is.EqualTo(new[] { "loop", "loop", "loop" }));
                Assert.That(renderer.IsPlaying, Is.True);

                Assert.That(renderer.OverrideCurrentState("once"), Is.True);
                renderer.Advance(1.1f);
                Assert.That(events, Is.EqualTo(new[] { "loop", "loop", "loop", "once" }));
                Assert.That(renderer.IsPlaying, Is.False);
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator CompletionCallbacksCanDisableOrReplacePlaybackDuringAdvance()
        {
            foreach (bool disable in new[] { true, false })
            {
                LottieAsset motion = CreateMotion("completion-callback");
                LottieAnimatorState state = PlaybackState(
                    "playing", motion, true, 0, true, LottieAnimatorPlaybackMode.Forward,
                    Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
                LottieAnimatorController controller = Controller(
                    "completion-callback-machine", "playing", new[] { state },
                    Array.Empty<LottieAnimatorParameter>(), Array.Empty<LottieAnimatorTransition>(),
                    new[]
                    {
                        CompletionInteraction(
                            LottieAnimatorInteractionType.OnLoopComplete, "playing", "complete")
                    });
                LottieRenderer renderer = CreateRenderer(controller, "completion callback renderer", false);
                int callbacks = 0;
                try
                {
                    renderer.StateMachineCustomEvent += _ =>
                    {
                        callbacks++;
                        if (disable)
                            renderer.enabled = false;
                        else
                            renderer.Asset = motion;
                    };
                    Assert.That(renderer.StartStateMachine(), Is.True);

                    Assert.DoesNotThrow(() => renderer.Advance(1.1f));

                    Assert.That(callbacks, Is.EqualTo(1));
                    Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));
                    Assert.That(renderer.IsPlaying, Is.False);
                    Assert.That(renderer.enabled, Is.EqualTo(!disable));
                    if (!disable)
                    {
                        Assert.That(renderer.Controller, Is.Null);
                        Assert.That(renderer.TimeSeconds, Is.Zero);
                    }
                }
                finally
                {
                    Destroy(renderer, controller, motion);
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator CompletionCallbackStateOverridePreservesReverseDirection()
        {
            LottieAsset motion = CreateMotion("completion-direction");
            LottieAnimatorState forward = PlaybackState(
                "forward", motion, true, 0, true, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState reverse = PlaybackState(
                "reverse", motion, false, 0, true, LottieAnimatorPlaybackMode.Reverse,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorController controller = Controller(
                "completion-direction-machine", "forward", new[] { forward, reverse },
                Array.Empty<LottieAnimatorParameter>(), Array.Empty<LottieAnimatorTransition>(),
                new[]
                {
                    CompletionInteraction(
                        LottieAnimatorInteractionType.OnLoopComplete, "forward", "reverse")
                });
            LottieRenderer renderer = CreateRenderer(controller, "completion direction renderer", false);
            try
            {
                renderer.StateMachineCustomEvent += _ =>
                    Assert.That(renderer.OverrideCurrentState("reverse"), Is.True);
                Assert.That(renderer.StartStateMachine(), Is.True);

                renderer.Advance(1.1f);

                Assert.That(renderer.CurrentStateName, Is.EqualTo("reverse"));
                Assert.That(renderer.TimeSeconds, Is.EqualTo(1f).Within(0.00001f));
                renderer.Advance(0.25f);
                Assert.That(renderer.TimeSeconds, Is.EqualTo(0.75f).Within(0.00001f));
                Assert.That(renderer.IsPlaying, Is.True);
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator CompletionInteractionTransitionPreservesReverseDirection()
        {
            foreach (bool finiteLoop in new[] { false, true })
            {
                LottieAsset motion = CreateMotion("completion-interaction-direction");
                var go = new LottieAnimatorParameter("go", "go", LottieAnimatorParameterType.Event);
                LottieAnimatorState forward = PlaybackState(
                    "forward", motion, finiteLoop, finiteLoop ? 1 : 0, true,
                    LottieAnimatorPlaybackMode.Forward,
                    Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
                LottieAnimatorState reverse = PlaybackState(
                    "reverse", motion, false, 0, true, LottieAnimatorPlaybackMode.Reverse,
                    Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
                var completion = new LottieAnimatorInteraction(
                    LottieAnimatorInteractionType.OnComplete,
                    false,
                    string.Empty,
                    "forward",
                    new[]
                    {
                        new LottieAnimatorAction(
                            LottieAnimatorActionType.Fire, "go", false, null, null, string.Empty)
                    });
                LottieAnimatorController controller = Controller(
                    "completion-interaction-direction-machine", "forward", new[] { forward, reverse },
                    new[] { go }, new[] { EventTransition("forward", "reverse", "go") },
                    new[] { completion });
                LottieRenderer renderer = CreateRenderer(
                    controller, "completion interaction direction renderer", false);
                try
                {
                    Assert.That(renderer.StartStateMachine(), Is.True);
                    renderer.Advance(1.1f);

                    Assert.That(renderer.CurrentStateName, Is.EqualTo("reverse"));
                    Assert.That(renderer.TimeSeconds, Is.EqualTo(1f).Within(0.00001f));
                    renderer.Advance(0.25f);
                    Assert.That(renderer.TimeSeconds, Is.EqualTo(0.75f).Within(0.00001f));
                    Assert.That(renderer.IsPlaying, Is.True);
                }
                finally
                {
                    Destroy(renderer, controller, motion);
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator MarkerCallbackAssetReplacementWinsWithinAndAcrossPlaybackBoundary()
        {
            foreach (float advance in new[] { 0.75f, 1.25f })
            {
                LottieAsset motion = CreateMotion(
                    "marker-callback", new[] { new LottieMarker("replace", 0.5f, 0f) });
                LottieAnimatorState state = PlaybackState(
                    "playing", motion, true, 0, true, LottieAnimatorPlaybackMode.Forward,
                    Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
                LottieAnimatorController controller = Controller(
                    "marker-callback-machine", "playing", new[] { state },
                    Array.Empty<LottieAnimatorParameter>(), Array.Empty<LottieAnimatorTransition>());
                LottieRenderer renderer = CreateRenderer(controller, "marker callback renderer", false);
                int callbacks = 0;
                try
                {
                    renderer.MarkerReached += _ =>
                    {
                        callbacks++;
                        renderer.Asset = motion;
                    };
                    Assert.That(renderer.StartStateMachine(), Is.True);

                    Assert.DoesNotThrow(() => renderer.Advance(advance));

                    Assert.That(callbacks, Is.EqualTo(1));
                    Assert.That(renderer.Controller, Is.Null);
                    Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));
                    Assert.That(renderer.TimeSeconds, Is.Zero);
                    Assert.That(renderer.IsPlaying, Is.False);
                }
                finally
                {
                    Destroy(renderer, controller, motion);
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator BounceKeepsReversedDirectionWhenMarkerCallbackInterruptsTheReturnLeg()
        {
            LottieAsset motion = CreateMotion(
                "bounce-marker", new[] { new LottieMarker("return", 0.8f, 0f) });
            LottieAnimatorState state = PlaybackState(
                "bouncing", motion, true, 0, true, LottieAnimatorPlaybackMode.Bounce,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorController controller = Controller(
                "bounce-marker-machine", "bouncing", new[] { state },
                Array.Empty<LottieAnimatorParameter>(), Array.Empty<LottieAnimatorTransition>());
            LottieRenderer renderer = CreateRenderer(controller, "bounce marker renderer", false);
            int callbacks = 0;
            try
            {
                renderer.MarkerReached += _ =>
                {
                    // Forward crossing first, then the return leg after the bounce at 1 s.
                    if (++callbacks == 2)
                        renderer.Pause();
                };
                Assert.That(renderer.StartStateMachine(), Is.True);

                renderer.Advance(1.3f);

                Assert.That(callbacks, Is.EqualTo(2));
                Assert.That(renderer.TimeSeconds, Is.EqualTo(0.7f).Within(0.0001f));
                renderer.Play();
                renderer.Advance(0.1f);
                Assert.That(renderer.TimeSeconds, Is.EqualTo(0.6f).Within(0.0001f),
                    "Playback resumed in the pre-bounce direction.");
                Assert.That(callbacks, Is.EqualTo(2));
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator StoppedCallbackCanAssignAssetWithoutRecursiveStopNotification()
        {
            foreach (string operation in new[] { "asset", "controller", "disable" })
            {
                LottieAsset motion = CreateMotion("stopped-callback");
                LottieAnimatorState state = PlaybackState(
                    "playing", motion, true, 0, true, LottieAnimatorPlaybackMode.Forward,
                    Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
                LottieAnimatorController controller = Controller(
                    "stopped-callback-machine", "playing", new[] { state },
                    Array.Empty<LottieAnimatorParameter>(), Array.Empty<LottieAnimatorTransition>());
                LottieRenderer renderer = CreateRenderer(controller, "stopped callback renderer", false);
                int callbacks = 0;
                try
                {
                    renderer.StateMachineStopped += () =>
                    {
                        callbacks++;
                        // Bound the regression so a recursive notification cannot crash the editor.
                        if (callbacks == 1)
                            renderer.Asset = motion;
                    };
                    Assert.That(renderer.StartStateMachine(), Is.True);

                    if (operation == "asset")
                        renderer.Asset = motion;
                    else if (operation == "controller")
                        renderer.Controller = null;
                    else
                        renderer.enabled = false;

                    Assert.That(callbacks, Is.EqualTo(1), operation);
                    Assert.That(renderer.Controller, Is.Null);
                    Assert.That(renderer.Asset, Is.SameAs(motion));
                    Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));
                    Assert.That(renderer.IsPlaying, Is.False);
                }
                finally
                {
                    Destroy(renderer, controller, motion);
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator TransitionCallbacksCanReplacePlaybackWithoutStalePipelineContinuation()
        {
            foreach (string callback in new[]
                     {
                         "transition", "exit", "enter", "changed", "exit-action", "entry-action"
                     })
            {
                LottieAsset motion = CreateMotion("transition-callback");
                LottieAnimatorState idle = PlaybackState(
                    "idle", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                    Array.Empty<LottieAnimatorAction>(), new[] { CustomEventAction("exit-action") });
                LottieAnimatorState active = PlaybackState(
                    "active", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                    new[] { CustomEventAction("entry-action") }, Array.Empty<LottieAnimatorAction>());
                LottieAnimatorController controller = Controller(
                    "transition-callback-machine", "idle", new[] { idle, active },
                    new[] { NumericInput("go", 0d) },
                    new[] { NumericTransition("idle", "active", "go", LottieAnimatorComparison.Equal, 1d) });
                LottieRenderer renderer = CreateRenderer(controller, "transition callback renderer", false);
                int callbacks = 0;
                try
                {
                    Assert.That(renderer.StartStateMachine(), Is.True);
                    renderer.StateMachineTransitioned += _ => Replace("transition");
                    renderer.StateMachineStateExited += _ => Replace("exit");
                    renderer.StateMachineStateEntered += _ => Replace("enter");
                    renderer.StateChanged += _ => Replace("changed");
                    renderer.StateMachineCustomEvent += Replace;

                    Assert.DoesNotThrow(() => renderer.SetNumericInput("go", 1d), callback);

                    Assert.That(callbacks, Is.EqualTo(1), callback);
                    Assert.That(renderer.Controller, Is.Null, callback);
                    Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));
                    Assert.That(renderer.TimeSeconds, Is.Zero);

                    void Replace(string source)
                    {
                        if (source != callback)
                            return;
                        callbacks++;
                        renderer.Asset = motion;
                    }
                }
                finally
                {
                    Destroy(renderer, controller, motion);
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator TransitionCallbackSeekIsNotReplayedByTheInterruptedPipeline()
        {
            LottieAsset motion = CreateMotion("transition-seek");
            LottieAnimatorState idle = PlaybackState(
                "idle", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState active = PlaybackState(
                "active", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorController controller = Controller(
                "transition-seek-machine", "idle", new[] { idle, active },
                new[] { NumericInput("go", 0d) },
                new[] { NumericTransition("idle", "active", "go", LottieAnimatorComparison.Equal, 1d) });
            LottieRenderer renderer = CreateRenderer(controller, "transition seek renderer", false);
            int callbacks = 0;
            try
            {
                Assert.That(renderer.StartStateMachine(), Is.True);
                renderer.StateMachineTransitioned += _ =>
                {
                    callbacks++;
                    if (callbacks == 1)
                        renderer.SeekSeconds(0.6f);
                };

                Assert.That(renderer.SetNumericInput("go", 1d), Is.True);

                Assert.That(callbacks, Is.EqualTo(1));
                Assert.That(renderer.CurrentStateName, Is.EqualTo("idle"));
                Assert.That(renderer.TimeSeconds, Is.EqualTo(0.6f).Within(0.00001f));
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator FinalStateStopCallbackReplacementEndsTheInterruptedOperation()
        {
            foreach (string operation in new[] { "start", "override", "input" })
            {
                LottieAsset motion = CreateMotion("final-callback");
                LottieAnimatorState idle = PlaybackState(
                    "idle", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                    Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
                var final = new LottieAnimatorState("final", "final", motion, Vector2.zero);
                final.SetDotLottieV2Data(
                    LottieAnimatorStateKind.Playback, motion.AnimationId, motion,
                    true, false, false, 0, true, false, true, true, true,
                    LottieAnimatorPlaybackMode.Forward, true, 1d, false, string.Empty,
                    false, 0u, Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
                LottieAnimatorController controller = Controller(
                    "final-callback-machine", operation == "start" ? "final" : "idle",
                    new[] { idle, final }, new[] { NumericInput("go", 0d) },
                    new[] { NumericTransition("idle", "final", "go", LottieAnimatorComparison.Equal, 1d) });
                LottieRenderer renderer = CreateRenderer(controller, "final callback renderer", false);
                int stopped = 0;
                int started = 0;
                try
                {
                    if (operation != "start")
                        Assert.That(renderer.StartStateMachine(), Is.True);
                    renderer.StateMachineStarted += () => started++;
                    renderer.StateMachineStopped += () =>
                    {
                        stopped++;
                        renderer.Asset = motion;
                    };

                    Assert.DoesNotThrow(() =>
                    {
                        if (operation == "start")
                            renderer.StartStateMachine();
                        else if (operation == "override")
                            renderer.OverrideCurrentState("final");
                        else
                            renderer.SetNumericInput("go", 1d);
                    }, operation);

                    Assert.That(stopped, Is.EqualTo(1), operation);
                    Assert.That(started, Is.Zero, "A released machine must not announce a stale start.");
                    Assert.That(renderer.Controller, Is.Null);
                    Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));
                    Assert.That(renderer.TimeSeconds, Is.Zero);
                }
                finally
                {
                    Destroy(renderer, controller, motion);
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator TraversalLimitCallbackCanReplacePlaybackOrRetainReversePlayback()
        {
            foreach (bool replace in new[] { false, true })
            {
                LottieAsset motion = CreateMotion("traversal-limit");
                LottieAnimatorState state = PlaybackState(
                    "reverse", motion, true, 0, true, LottieAnimatorPlaybackMode.Reverse,
                    Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
                LottieAnimatorController controller = Controller(
                    "traversal-limit-machine", "reverse", new[] { state },
                    Array.Empty<LottieAnimatorParameter>(), Array.Empty<LottieAnimatorTransition>());
                LottieRenderer renderer = CreateRenderer(controller, "traversal limit renderer", false);
                int errors = 0;
                try
                {
                    renderer.StateMachineError += _ =>
                    {
                        errors++;
                        if (replace)
                            renderer.Asset = motion;
                    };
                    Assert.That(renderer.StartStateMachine(), Is.True);
                    LogAssert.Expect(
                        LogType.Error,
                        "State machine 'traversal-limit-machine' exceeded 1024 playback boundaries in one Advance call.");

                    Assert.DoesNotThrow(() => renderer.Advance(1025.5f));

                    Assert.That(errors, Is.EqualTo(1));
                    if (replace)
                    {
                        Assert.That(renderer.Controller, Is.Null);
                        Assert.That(renderer.TimeSeconds, Is.Zero);
                        Assert.That(renderer.IsPlaying, Is.False);
                    }
                    else
                    {
                        Assert.That(renderer.CurrentStateName, Is.EqualTo("reverse"));
                        renderer.Advance(0.25f);
                        Assert.That(renderer.TimeSeconds, Is.EqualTo(0.75f).Within(0.00001f));
                        Assert.That(renderer.IsPlaying, Is.True);
                    }
                }
                finally
                {
                    Destroy(renderer, controller, motion);
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator SameAnimationTweenLocksInputsAndDelaysEntryWhileCrossAnimationIsImmediate()
        {
            LottieAsset firstMotion = CreateMotion("first");
            LottieAsset secondMotion = CreateMotion("second");
            LottieAnimatorParameter same = NumericInput("same", 0d);
            LottieAnimatorParameter cross = NumericInput("cross", 0d);
            LottieAnimatorState idle = PlaybackState(
                "idle",
                firstMotion,
                false,
                0,
                true,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState sameTarget = PlaybackState(
                "sameTarget",
                firstMotion,
                false,
                0,
                true,
                LottieAnimatorPlaybackMode.Forward,
                new[] { CustomEventAction("sameEntered") },
                Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState crossTarget = PlaybackState(
                "crossTarget",
                secondMotion,
                false,
                0,
                false,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            LottieAnimatorTransition sameTransition = NumericTransition(
                "idle",
                "sameTarget",
                "same",
                LottieAnimatorComparison.Equal,
                1d,
                true);
            LottieAnimatorTransition crossTransition = NumericTransition(
                "idle",
                "crossTarget",
                "cross",
                LottieAnimatorComparison.Equal,
                1d,
                true);
            LottieAnimatorController controller = Controller(
                "tween-machine",
                "idle",
                new[] { idle, sameTarget, crossTarget },
                new[] { same, cross },
                new[] { sameTransition, crossTransition });
            LottieRenderer renderer = CreateRenderer(controller, "tween renderer", false);
            var events = new List<string>();
            try
            {
                renderer.StateMachineCustomEvent += events.Add;
                Assert.That(renderer.StartStateMachine(), Is.True);
                renderer.Advance(0.4f);
                Assert.That(renderer.SetNumericInput("same", 1d), Is.True);
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Tweening));
                Assert.That(renderer.CurrentStateName, Is.EqualTo("idle"));
                Assert.That(renderer.SetNumericInput("cross", 1d), Is.False);
                Assert.That(events, Is.Empty);

                renderer.Pause();
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Tweening));
                Assert.That(renderer.IsPlaying, Is.False);

                renderer.Advance(0.5f);
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Tweening));
                Assert.That(renderer.CurrentStateName, Is.EqualTo("idle"));
                renderer.Advance(0.5f);
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Running));
                Assert.That(renderer.CurrentStateName, Is.EqualTo("sameTarget"));
                Assert.That(events, Is.EqualTo(new[] { "sameEntered" }));
                Assert.That(renderer.IsPlaying, Is.False, "Pause during a tween remains authoritative");

                Assert.That(renderer.SetNumericInput("same", 0d), Is.True);
                Assert.That(renderer.SetNumericInput("cross", 1d), Is.True);
                Assert.That(renderer.OverrideCurrentState("idle", false), Is.True);
                Assert.That(renderer.SetNumericInput("cross", 1d), Is.True);
                Assert.That(renderer.CurrentStateName, Is.EqualTo("crossTarget"));
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Running));
                Assert.That(renderer.Asset, Is.SameAs(secondMotion));
            }
            finally
            {
                Destroy(renderer, controller, firstMotion, secondMotion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator RendererActionsMarkerFallbackCurrentAnimationAndBackgroundArePlumbed()
        {
            var markers = new[] { new LottieMarker("middle", 0.2f, 0.4f) };
            LottieAsset motion = CreateMotion("actions", markers, true);
            var actions = new[]
            {
                new LottieAnimatorAction(
                    LottieAnimatorActionType.SetTheme,
                    string.Empty,
                    true,
                    StringOperand("night"),
                    null,
                    string.Empty),
                new LottieAnimatorAction(
                    LottieAnimatorActionType.SetFrame,
                    string.Empty,
                    true,
                    NumericOperand(8d),
                    null,
                    string.Empty),
                new LottieAnimatorAction(
                    LottieAnimatorActionType.SetProgress,
                    string.Empty,
                    true,
                    NumericOperand(25d),
                    null,
                    string.Empty)
            };
            LottieAnimatorState marked = PlaybackState(
                "marked", motion, false, 0, false, LottieAnimatorPlaybackMode.Reverse,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>(),
                "middle", true, 0x12345678u);
            LottieAnimatorState missing = PlaybackState(
                "missing", motion, false, 0, false, LottieAnimatorPlaybackMode.Reverse,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>(), "absent");
            LottieAnimatorState actionState = PlaybackState(
                "actions", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                actions, Array.Empty<LottieAnimatorAction>());
            var current = new LottieAnimatorState("current", "current", null, Vector2.zero);
            current.SetDotLottieV2Data(
                LottieAnimatorStateKind.Playback,
                string.Empty,
                null,
                true,
                false,
                false,
                0,
                true,
                false,
                false,
                false,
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
            LottieAnimatorController controller = Controller(
                "renderer-action-machine",
                "marked",
                new[] { marked, missing, actionState, current },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>());
            LottieRenderer renderer = CreateRenderer(controller, "renderer action renderer", false);
            try
            {
                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.TimeSeconds, Is.EqualTo(0.6f).Within(0.0001f));
                Assert.That(renderer.HasStateBackgroundColor, Is.True);
                Assert.That(renderer.StateBackgroundColor, Is.EqualTo(0x12345678u));

                Assert.That(renderer.OverrideCurrentState("missing"), Is.True);
                Assert.That(renderer.TimeSeconds, Is.EqualTo(1f).Within(0.0001f));
                Assert.That(renderer.HasStateBackgroundColor, Is.False);

                Assert.That(renderer.OverrideCurrentState("actions"), Is.True);
                Assert.That(renderer.ActiveThemeId, Is.EqualTo("night"));
                Assert.That(renderer.TimeSeconds, Is.EqualTo(0.25f).Within(0.0001f));
                Assert.That(renderer.OverrideCurrentState("current"), Is.True);
                Assert.That(renderer.Asset, Is.SameAs(motion));
                Assert.That(renderer.TimeSeconds, Is.Zero.Within(0.0001f));
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator InvalidThemeEmitsOneVisibleErrorAndPreservesPlayableState()
        {
            LottieAsset motion = CreateMotion("invalid-theme");
            var invalidTheme = new LottieAnimatorAction(
                LottieAnimatorActionType.SetTheme,
                string.Empty,
                true,
                StringOperand("missing"),
                null,
                string.Empty);
            LottieAnimatorState state = PlaybackState(
                "state", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                new[] { invalidTheme }, Array.Empty<LottieAnimatorAction>());
            LottieAnimatorController controller = Controller(
                "invalid-theme-machine",
                "state",
                new[] { state },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>());
            LottieRenderer renderer = CreateRenderer(controller, "invalid theme renderer", false);
            var errors = new List<string>();
            try
            {
                renderer.StateMachineError += errors.Add;
                LogAssert.Expect(LogType.Error, new Regex("could not apply theme 'missing'"));
                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.CurrentStateName, Is.EqualTo("state"));
                Assert.That(renderer.Asset, Is.SameAs(motion));
                Assert.That(renderer.ActiveThemeId, Is.Empty);
                Assert.That(errors, Has.Count.EqualTo(1));
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator InvalidActionOperandsEmitVisibleErrorsAndPreserveValidValues()
        {
            LottieAsset motion = CreateMotion("invalid-operands");
            LottieAnimatorParameter number = NumericInput("number", 2d);
            var actions = new[]
            {
                new LottieAnimatorAction(
                    LottieAnimatorActionType.SetFrame,
                    string.Empty,
                    true,
                    NumericOperand(5d),
                    null,
                    string.Empty),
                new LottieAnimatorAction(
                    LottieAnimatorActionType.SetFrame,
                    string.Empty,
                    true,
                    StringOperand("bad-frame"),
                    null,
                    string.Empty),
                new LottieAnimatorAction(
                    LottieAnimatorActionType.SetProgress,
                    string.Empty,
                    true,
                    StringOperand("bad-progress"),
                    null,
                    string.Empty),
                new LottieAnimatorAction(
                    LottieAnimatorActionType.SetNumeric,
                    "number",
                    true,
                    StringOperand("bad-number"),
                    null,
                    string.Empty)
            };
            LottieAnimatorState state = PlaybackState(
                "state", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                actions, Array.Empty<LottieAnimatorAction>());
            LottieAnimatorController controller = Controller(
                "invalid-operand-machine",
                "state",
                new[] { state },
                new[] { number },
                Array.Empty<LottieAnimatorTransition>());
            LottieRenderer renderer = CreateRenderer(controller, "invalid operand renderer", false);
            var errors = new List<string>();
            try
            {
                renderer.StateMachineError += errors.Add;
                LogAssert.Expect(LogType.Error, new Regex("invalid SetFrame operand"));
                LogAssert.Expect(LogType.Error, new Regex("invalid SetProgress operand"));
                LogAssert.Expect(LogType.Error, new Regex("could not execute action SetNumeric"));
                Assert.That(renderer.StartStateMachine(), Is.True);

                Assert.That(renderer.TimeSeconds, Is.EqualTo(0.5f).Within(0.0001f));
                Assert.That(renderer.TryGetNumericInput("number", out double value), Is.True);
                Assert.That(value, Is.EqualTo(2d));
                Assert.That(errors, Has.Count.EqualTo(3));
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator DestroyEmitsOneStopAndReleasesTheActiveMachine()
        {
            LottieAsset motion = CreateMotion("destroy");
            LottieAnimatorState state = PlaybackState(
                "state", motion, false, 0, true, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorController controller = Controller(
                "destroy-machine",
                "state",
                new[] { state },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>());
            LottieRenderer renderer = CreateRenderer(controller, "destroy renderer", false);
            var stops = 0;
            renderer.StateMachineStopped += () => stops++;
            Assert.That(renderer.StartStateMachine(), Is.True);

            Object.Destroy(renderer.gameObject);
            yield return null;
            renderer = null;
            Assert.That(stops, Is.EqualTo(1));
            Object.Destroy(controller);
            Object.Destroy(motion);
        }

        [UnityTest]
        public IEnumerator ZeroDurationControllerFailsClosedWithoutCreatingRuntimeState()
        {
            LottieAsset source = CreateMotion("zero-source");
            var zero = ScriptableObject.CreateInstance<LottieAsset>();
            zero.name = "zero";
            zero.SetImportedData(
                "zero",
                "zero",
                "5.12.1",
                32,
                32,
                10f,
                0f,
                0f,
                RenderPath.Mesh,
                LottieFeature.None,
                string.Empty,
                string.Empty,
                source.BakedIr.ToArray(),
                source.SourceJsonUtf8.ToArray(),
                Array.Empty<LottieMarker>());
            LottieAnimatorState state = PlaybackState(
                "zero", zero, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            controller.name = "zero-machine";
            controller.SetDotLottieV2ImportedData(
                "zero-machine",
                "zero-machine",
                true,
                "s/zero-machine.json",
                "test-hash",
                new byte[] { 1 },
                string.Empty,
                new[] { state },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>(),
                Array.Empty<LottieAnimatorInteraction>(),
                "zero");
            LottieRenderer renderer = CreateRenderer(controller, "zero renderer", false);
            try
            {
                LogAssert.Expect(LogType.Error, new Regex("unresolved animation 'zero'"));
                Assert.That(renderer.StartStateMachine(), Is.False);
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));
                Assert.That(renderer.CurrentStateName, Is.Empty);
            }
            finally
            {
                Destroy(renderer, controller, zero, source);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator HostRoutedLayerInteractionsRequireExactLayerAndOpenUrlIsDefaultDenied()
        {
            LottieAsset motion = CreateMotion("interactions");
            LottieAnimatorParameter flag = BooleanInput("flag", false);
            LottieAnimatorState idle = PlaybackState(
                "idle",
                motion,
                false,
                0,
                false,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            var setFlag = new LottieAnimatorAction(
                LottieAnimatorActionType.SetBoolean,
                "flag",
                true,
                BooleanOperand(true),
                null,
                string.Empty);
            var openUrl = new LottieAnimatorAction(
                LottieAnimatorActionType.OpenUrl,
                string.Empty,
                false,
                null,
                StringOperand("https://example.com"),
                "_blank");
            var interactions = new[]
            {
                new LottieAnimatorInteraction(
                    LottieAnimatorInteractionType.PointerDown,
                    true,
                    "Button",
                    string.Empty,
                    new[] { setFlag, openUrl })
            };
            LottieAnimatorController controller = Controller(
                "interaction-machine",
                "idle",
                new[] { idle },
                new[] { flag },
                Array.Empty<LottieAnimatorTransition>(),
                interactions);
            LottieRenderer renderer = CreateRenderer(controller, "interaction renderer", false);
            var events = new List<string>();
            try
            {
                renderer.OpenUrlRequested += _ => events.Add("request");
                renderer.OpenUrlBlocked += _ => events.Add("blocked");
                renderer.StateMachineError += _ => events.Add("error");
                Assert.That(renderer.StartStateMachine(), Is.True);

                Assert.That(
                    renderer.PostStateMachineEvent(
                        LottieAnimatorInteractionType.PointerDown,
                        new Vector2(10f, 20f)),
                    Is.True);
                Assert.That(renderer.TryGetBooleanInput("flag", out bool value), Is.True);
                Assert.That(value, Is.False);
                Assert.That(events, Is.Empty);

                Assert.That(
                    renderer.PostStateMachineEvent(
                        LottieAnimatorInteractionType.PointerDown,
                        Vector2.zero,
                        "button"),
                    Is.True);
                Assert.That(renderer.TryGetBooleanInput("flag", out value), Is.True);
                Assert.That(value, Is.False);

                LogAssert.Expect(
                    LogType.Error,
                    new Regex("blocked OpenUrl 'https://example.com'"));
                Assert.That(
                    renderer.PostStateMachineEvent(
                        LottieAnimatorInteractionType.PointerDown,
                        Vector2.zero,
                        "Button"),
                    Is.True);
                Assert.That(renderer.TryGetBooleanInput("flag", out value), Is.True);
                Assert.That(value, Is.True);
                Assert.That(events, Is.EqualTo(new[] { "blocked", "error" }));
                Assert.That(renderer.OpenUrlAllowedPatternCount, Is.Zero);
                Assert.That(renderer.OpenUrlRequiresUserInteraction, Is.True);
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator EveryHostRoutedPointerTypeExecutesInDeclarationOrder()
        {
            LottieAsset motion = CreateMotion("all-pointer-types");
            LottieAnimatorState idle = PlaybackState(
                "idle", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            var pointerTypes = new[]
            {
                LottieAnimatorInteractionType.PointerUp,
                LottieAnimatorInteractionType.PointerDown,
                LottieAnimatorInteractionType.PointerEnter,
                LottieAnimatorInteractionType.PointerMove,
                LottieAnimatorInteractionType.PointerExit,
                LottieAnimatorInteractionType.Click
            };
            var interactions = new LottieAnimatorInteraction[pointerTypes.Length];
            for (var index = 0; index < pointerTypes.Length; index++)
            {
                interactions[index] = new LottieAnimatorInteraction(
                    pointerTypes[index],
                    false,
                    string.Empty,
                    string.Empty,
                    new[] { CustomEventAction(pointerTypes[index].ToString()) });
            }
            LottieAnimatorController controller = Controller(
                "all-pointer-machine",
                "idle",
                new[] { idle },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>(),
                interactions);
            LottieRenderer renderer = CreateRenderer(controller, "all pointer renderer", false);
            var events = new List<string>();
            try
            {
                renderer.StateMachineCustomEvent += events.Add;
                Assert.That(renderer.StartStateMachine(), Is.True);
                for (var index = 0; index < pointerTypes.Length; index++)
                {
                    Assert.That(
                        renderer.PostStateMachineEvent(pointerTypes[index], Vector2.one),
                        Is.True);
                }
                Assert.That(events, Is.EqualTo(new[]
                {
                    "PointerUp", "PointerDown", "PointerEnter",
                    "PointerMove", "PointerExit", "Click"
                }));
                Assert.That(
                    renderer.PostStateMachineEvent(
                        LottieAnimatorInteractionType.OnComplete,
                        Vector2.zero),
                    Is.False);
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator EventFireNotificationsPrecedeTransitionsAndEntryFireCascades()
        {
            LottieAsset motion = CreateMotion("event-order");
            var go = new LottieAnimatorParameter("go", "go", LottieAnimatorParameterType.Event);
            var next = new LottieAnimatorParameter(
                "next",
                "next",
                LottieAnimatorParameterType.Event);
            LottieAnimatorState idle = PlaybackState(
                "idle", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState middle = PlaybackState(
                "middle", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                new[]
                {
                    new LottieAnimatorAction(
                        LottieAnimatorActionType.Fire,
                        "next",
                        false,
                        null,
                        null,
                        string.Empty)
                },
                Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState final = PlaybackState(
                "final", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorTransition goTransition = EventTransition("idle", "middle", "go");
            LottieAnimatorTransition nextTransition = EventTransition("middle", "final", "next");
            LottieAnimatorController controller = Controller(
                "event-order-machine",
                "idle",
                new[] { idle, middle, final },
                new[] { go, next },
                new[] { goTransition, nextTransition });
            LottieRenderer renderer = CreateRenderer(controller, "event order renderer", false);
            var events = new List<string>();
            try
            {
                renderer.StateMachineEventFired += value => events.Add("fire:" + value);
                renderer.StateMachineTransitioned += value => events.Add(
                    "transition:" + value.PreviousStateName + "->" + value.StateName);
                renderer.StateMachineStateEntered += value => events.Add("enter:" + value);
                Assert.That(renderer.StartStateMachine(), Is.True);
                events.Clear();

                Assert.That(renderer.FireEvent("go"), Is.True);
                Assert.That(renderer.CurrentStateName, Is.EqualTo("final"));
                Assert.That(events, Is.EqualTo(new[]
                {
                    "fire:go",
                    "transition:idle->middle",
                    "enter:middle",
                    "fire:next",
                    "transition:middle->final",
                    "enter:final"
                }));
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator EmbeddedSelectionIsOptInAndExplicitControllerHasPrecedence()
        {
            LottieAsset motion = CreateMotion("embedded");
            LottieAnimatorController embedded = Controller(
                "embedded-machine",
                "embeddedState",
                new[]
                {
                    PlaybackState(
                        "embeddedState",
                        motion,
                        false,
                        0,
                        false,
                        LottieAnimatorPlaybackMode.Forward,
                        Array.Empty<LottieAnimatorAction>(),
                        Array.Empty<LottieAnimatorAction>())
                },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>());
            LottieAnimatorController explicitController = Controller(
                "explicit-machine",
                "explicitState",
                new[]
                {
                    PlaybackState(
                        "explicitState",
                        motion,
                        false,
                        0,
                        false,
                        LottieAnimatorPlaybackMode.Forward,
                        Array.Empty<LottieAnimatorAction>(),
                        Array.Empty<LottieAnimatorAction>())
                },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>());
            motion.SetEmbeddedControllers(new[] { embedded }, embedded);
            var gameObject = new GameObject("embedded renderer");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.PlayOnEnable = true;
            renderer.BackendPreference = LottieBackendPreference.Managed;
            renderer.Asset = motion;
            gameObject.SetActive(true);
            try
            {
                Assert.That(renderer.ActiveStateMachineId, Is.Empty);
                Assert.That(renderer.IsPlaying, Is.True);
                Assert.That(renderer.LoadInitialEmbeddedStateMachine(), Is.True);
                Assert.That(renderer.ActiveStateMachineId, Is.EqualTo("embedded-machine"));
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));
                Assert.That(renderer.IsPlaying, Is.False);

                renderer.Controller = explicitController;
                Assert.That(renderer.ActiveStateMachineId, Is.EqualTo("explicit-machine"));
                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.CurrentStateName, Is.EqualTo("explicitState"));

                renderer.Controller = null;
                Assert.That(renderer.ActiveStateMachineId, Is.EqualTo("embedded-machine"));
                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.CurrentStateName, Is.EqualTo("embeddedState"));
            }
            finally
            {
                Object.Destroy(gameObject);
                Object.Destroy(embedded);
                Object.Destroy(explicitController);
                Object.Destroy(motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator EmbeddedReplacementAndClearStopOnceAndHonorReentrantSelection()
        {
            LottieAsset motion = CreateMotion("embedded-stop");
            LottieAnimatorController first = Controller(
                "first-machine",
                "first",
                new[]
                {
                    PlaybackState(
                        "first", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                        Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>())
                },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>());
            LottieAnimatorController second = Controller(
                "second-machine",
                "second",
                new[]
                {
                    PlaybackState(
                        "second", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                        Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>())
                },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>());
            motion.SetEmbeddedControllers(new[] { first, second }, first);
            var gameObject = new GameObject("embedded stop renderer");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.BackendPreference = LottieBackendPreference.Managed;
            renderer.Asset = motion;
            gameObject.SetActive(true);
            var events = new List<string>();
            try
            {
                renderer.StateMachineStopped += OnStopped;
                Assert.That(renderer.SelectEmbeddedStateMachine("first-machine"), Is.True);
                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.SelectEmbeddedStateMachine("second-machine"), Is.True);
                Assert.That(events, Is.EqualTo(new[] { "stop:first-machine" }));
                Assert.That(renderer.ActiveStateMachineId, Is.EqualTo("second-machine"));
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));

                Assert.That(renderer.StartStateMachine(), Is.True);
                renderer.StateMachineStopped += Reenter;
                events.Clear();
                renderer.ClearEmbeddedStateMachine();
                Assert.That(events, Is.EqualTo(new[] { "stop:second-machine", "reenter" }));
                Assert.That(renderer.ActiveStateMachineId, Is.EqualTo("first-machine"));
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));

                renderer.StateMachineStopped -= Reenter;
                Assert.That(renderer.StartStateMachine(), Is.True);
                events.Clear();
                renderer.ClearEmbeddedStateMachine();
                Assert.That(events, Is.EqualTo(new[] { "stop:first-machine" }));
                Assert.That(renderer.ActiveStateMachineId, Is.Empty);
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));

                void OnStopped()
                {
                    events.Add("stop:" + renderer.ActiveStateMachineId);
                }

                void Reenter()
                {
                    events.Add("reenter");
                    Assert.That(renderer.SelectEmbeddedStateMachine("first-machine"), Is.True);
                }
            }
            finally
            {
                Object.Destroy(gameObject);
                Object.Destroy(first);
                Object.Destroy(second);
                Object.Destroy(motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator GuardlessCycleStopsAtBoundAndEmitsOneVisibleError()
        {
            LottieAsset motion = CreateMotion("cycle");
            LottieAnimatorState a = PlaybackState(
                "a", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState b = PlaybackState(
                "b", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorController controller = Controller(
                "cycle-machine",
                "a",
                new[] { a, b },
                Array.Empty<LottieAnimatorParameter>(),
                new[] { ImmediateTransition("a", "b"), ImmediateTransition("b", "a") });
            LottieRenderer renderer = CreateRenderer(controller, "cycle renderer", false);
            var errors = new List<string>();
            try
            {
                renderer.StateMachineError += errors.Add;
                LogAssert.Expect(
                    LogType.Error,
                    new Regex("exceeded 20 transitions in one pipeline"));
                Assert.That(renderer.StartStateMachine(), Is.False);
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));
                Assert.That(errors, Has.Count.EqualTo(1));
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator FailedDestinationRetainsEventUntilReplacementCanCommit()
        {
            LottieAsset idleMotion = CreateMotion("rollback-idle");
            LottieAsset failingMotion = CreateMotion("rollback-failing");
            LottieAsset replacementMotion = CreateMotion("rollback-replacement");
            LottieAnimatorState idle = PlaybackState(
                "idle", idleMotion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>(),
                string.Empty, true, 0x2468ACE0u);
            LottieAnimatorState destination = PlaybackState(
                "destination", failingMotion, false, 0, false,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            var go = new LottieAnimatorParameter("go", "go", LottieAnimatorParameterType.Event);
            var transition = new LottieAnimatorTransition("go-transition", "idle", "destination");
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
            LottieAnimatorController controller = Controller(
                "rollback-machine",
                "idle",
                new[] { idle, destination },
                new[] { go },
                new[] { transition });
            LottieRenderer renderer = CreateRenderer(controller, "rollback renderer", false);
            try
            {
                renderer.BackgroundColor = new Color32(0x11, 0x22, 0x33, 0x44);
                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(
                    (Color32)renderer.EffectiveBackgroundColor,
                    Is.EqualTo(new Color32(0x24, 0x68, 0xAC, 0xE0)));
                Object.DestroyImmediate(failingMotion);
                failingMotion = null;
                LogAssert.Expect(
                    LogType.Error,
                    new Regex("previous state and pending Event were retained"));
                Assert.That(renderer.FireEvent("go"), Is.True);
                Assert.That(renderer.CurrentStateName, Is.EqualTo("idle"));
                Assert.That(renderer.Asset, Is.SameAs(idleMotion));
                Assert.That(
                    (Color32)renderer.EffectiveBackgroundColor,
                    Is.EqualTo(new Color32(0x24, 0x68, 0xAC, 0xE0)));
                Assert.That(renderer.OverrideCurrentState("idle"), Is.True);

                destination.SetDotLottieV2Data(
                    LottieAnimatorStateKind.Playback,
                    replacementMotion.AnimationId,
                    replacementMotion,
                    true,
                    false,
                    false,
                    0,
                    true,
                    false,
                    false,
                    false,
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
                renderer.Advance(0f);
                Assert.That(renderer.CurrentStateName, Is.EqualTo("destination"));
                Assert.That(renderer.Asset, Is.SameAs(replacementMotion));
                Assert.That(
                    (Color32)renderer.EffectiveBackgroundColor,
                    Is.EqualTo(new Color32(0x11, 0x22, 0x33, 0x44)));
            }
            finally
            {
                Destroy(renderer, controller, idleMotion, replacementMotion);
                if (failingMotion != null)
                    Object.Destroy(failingMotion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator PauseStopRestartDisableAndAssetSwapHaveExplicitLifecycle()
        {
            LottieAsset motion = CreateMotion("lifecycle");
            LottieAnimatorParameter value = NumericInput("value", 0d);
            LottieAnimatorState state = PlaybackState(
                "playing", motion, true, 0, true, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorController controller = Controller(
                "lifecycle-machine",
                "playing",
                new[] { state },
                new[] { value },
                Array.Empty<LottieAnimatorTransition>());
            LottieRenderer renderer = CreateRenderer(controller, "lifecycle renderer", false);
            var lifecycle = new List<string>();
            try
            {
                renderer.StateMachineStarted += () => lifecycle.Add("start");
                renderer.StateMachineStopped += () => lifecycle.Add("stop");
                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.IsPlaying, Is.True);
                renderer.Pause();
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Running));
                Assert.That(renderer.IsPlaying, Is.False);
                Assert.That(renderer.SetNumericInput("value", 4d), Is.True);
                renderer.Play();
                Assert.That(renderer.IsPlaying, Is.True);
                renderer.StopStateMachine();
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));
                Assert.That(renderer.IsPlaying, Is.False);
                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.TryGetNumericInput("value", out double retained), Is.True);
                Assert.That(retained, Is.EqualTo(4d), "stop/start retains official input state");

                renderer.gameObject.SetActive(false);
                Assert.That(lifecycle, Is.EqualTo(new[] { "start", "stop", "start", "stop" }));
                renderer.gameObject.SetActive(true);
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));
                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.TryGetNumericInput("value", out double reset), Is.True);
                Assert.That(reset, Is.Zero, "disable releases the runtime and its mutable inputs");

                renderer.Asset = motion;
                Assert.That(renderer.ActiveStateMachineId, Is.Empty);
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator EnterCallbackOverrideWinsAndRejectsStaleEntryActions()
        {
            LottieAsset motion = CreateMotion("reentrant");
            LottieAnimatorParameter go = NumericInput("go", 0d);
            LottieAnimatorState idle = PlaybackState(
                "idle", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState intermediate = PlaybackState(
                "intermediate", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                new[] { CustomEventAction("stale") }, Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState final = PlaybackState(
                "final", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                new[] { CustomEventAction("final") }, Array.Empty<LottieAnimatorAction>());
            LottieAnimatorController controller = Controller(
                "reentrant-machine",
                "idle",
                new[] { idle, intermediate, final },
                new[] { go },
                new[]
                {
                    NumericTransition(
                        "idle",
                        "intermediate",
                        "go",
                        LottieAnimatorComparison.Equal,
                        1d)
                });
            LottieRenderer renderer = CreateRenderer(controller, "reentrant renderer", false);
            var customEvents = new List<string>();
            try
            {
                renderer.StateMachineCustomEvent += customEvents.Add;
                renderer.StateMachineStateEntered += OnEntered;
                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.SetNumericInput("go", 1d), Is.True);

                Assert.That(renderer.CurrentStateName, Is.EqualTo("final"));
                Assert.That(customEvents, Is.EqualTo(new[] { "final" }));
                renderer.StateMachineStateEntered -= OnEntered;

                void OnEntered(string stateName)
                {
                    if (stateName == "intermediate")
                        Assert.That(renderer.OverrideCurrentState("final"), Is.True);
                }
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator FinalEntryMutationRoutesGlobalOnceAndRemainsStoppedLikePinnedTrace()
        {
            LottieAsset motion = CreateMotion("final-global");
            LottieAnimatorParameter rating = NumericInput("rating", 0d);
            var global = new LottieAnimatorState("global", "global", null, Vector2.zero);
            global.SetDotLottieV2Data(
                LottieAnimatorStateKind.Global,
                string.Empty,
                null,
                false,
                false,
                false,
                0,
                false,
                false,
                false,
                false,
                false,
                LottieAnimatorPlaybackMode.Forward,
                false,
                1d,
                false,
                string.Empty,
                false,
                0u,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState zero = PlaybackState(
                "star_0", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState one = PlaybackState(
                "star_1", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState five = PlaybackState(
                "star_5", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                new[]
                {
                    new LottieAnimatorAction(
                        LottieAnimatorActionType.SetNumeric,
                        "rating",
                        true,
                        NumericOperand(1d),
                        null,
                        string.Empty)
                },
                Array.Empty<LottieAnimatorAction>());
            five.SetDotLottieV2Data(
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
                five.EntryActions.ToArray(),
                Array.Empty<LottieAnimatorAction>());
            LottieAnimatorController controller = Controller(
                "final-global-machine",
                "global",
                new[] { global, zero, one, five },
                new[] { rating },
                new[]
                {
                    NumericTransition(
                        "global", "star_0", "rating", LottieAnimatorComparison.Equal, 0d),
                    NumericTransition(
                        "global", "star_1", "rating", LottieAnimatorComparison.Equal, 1d),
                    NumericTransition(
                        "global", "star_5", "rating", LottieAnimatorComparison.Equal, 5d)
                });
            LottieRenderer renderer = CreateRenderer(controller, "final global renderer", false);
            try
            {
                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.CurrentStateName, Is.EqualTo("star_0"));
                Assert.That(renderer.SetNumericInput("rating", 5d), Is.True);
                Assert.That(renderer.CurrentStateName, Is.EqualTo("star_1"));
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));
                Assert.That(renderer.SetNumericInput("rating", 3d), Is.True);
                Assert.That(renderer.CurrentStateName, Is.EqualTo("star_1"));
            }
            finally
            {
                Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        internal static LottieRenderer CreateRenderer(
            LottieAnimatorController controller,
            string name,
            bool playOnEnable)
        {
            var gameObject = new GameObject(name);
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.PlayOnEnable = playOnEnable;
            renderer.BackendPreference = LottieBackendPreference.Managed;
            renderer.Controller = controller;
            gameObject.SetActive(true);
            return renderer;
        }

        internal static LottieAnimatorController Controller(
            string machineId,
            string initial,
            LottieAnimatorState[] states,
            LottieAnimatorParameter[] inputs,
            LottieAnimatorTransition[] transitions,
            LottieAnimatorInteraction[] interactions = null)
        {
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            controller.name = machineId;
            controller.SetDotLottieV2ImportedData(
                machineId,
                machineId,
                true,
                "s/" + machineId + ".json",
                "test-hash",
                new byte[] { 1 },
                string.Empty,
                states,
                inputs,
                transitions,
                interactions ?? Array.Empty<LottieAnimatorInteraction>(),
                initial);
            Assert.That(controller.TryValidate(out string failure), Is.True, failure);
            return controller;
        }

        internal static LottieAnimatorState PlaybackState(
            string name,
            LottieAsset motion,
            bool loop,
            int loopCount,
            bool autoplay,
            LottieAnimatorPlaybackMode mode,
            LottieAnimatorAction[] entryActions,
            LottieAnimatorAction[] exitActions,
            string segment = "",
            bool hasBackgroundColor = false,
            uint backgroundColor = 0u)
        {
            var state = new LottieAnimatorState(name, name, motion, Vector2.zero);
            state.SetDotLottieV2Data(
                LottieAnimatorStateKind.Playback,
                motion.AnimationId,
                motion,
                true,
                loop,
                loopCount > 0,
                loopCount,
                true,
                autoplay,
                false,
                false,
                true,
                mode,
                true,
                1d,
                !string.IsNullOrEmpty(segment),
                segment,
                hasBackgroundColor,
                backgroundColor,
                entryActions,
                exitActions);
            return state;
        }

        internal static LottieAnimatorTransition NumericTransition(
            string source,
            string destination,
            string input,
            LottieAnimatorComparison comparison,
            double compareTo,
            bool tweened = false)
        {
            var transition = new LottieAnimatorTransition(
                source + "-" + destination,
                source,
                destination);
            transition.SetDotLottieV2Data(
                tweened
                    ? LottieAnimatorTransitionKind.Tweened
                    : LottieAnimatorTransitionKind.Immediate,
                tweened ? 1d : 0d,
                tweened ? new[] { 0d, 0d, 1d, 1d } : Array.Empty<double>(),
                new[]
                {
                    new LottieAnimatorCondition(
                        LottieAnimatorGuardKind.Numeric,
                        input,
                        comparison,
                        NumericOperand(compareTo))
                });
            return transition;
        }

        private static LottieAnimatorTransition ImmediateTransition(
            string source,
            string destination)
        {
            var transition = new LottieAnimatorTransition(
                source + "-" + destination,
                source,
                destination);
            transition.SetDotLottieV2Data(
                LottieAnimatorTransitionKind.Immediate,
                0d,
                Array.Empty<double>(),
                Array.Empty<LottieAnimatorCondition>());
            return transition;
        }

        private static LottieAnimatorTransition EventTransition(
            string source,
            string destination,
            string input)
        {
            var transition = new LottieAnimatorTransition(
                source + "-" + destination,
                source,
                destination);
            transition.SetDotLottieV2Data(
                LottieAnimatorTransitionKind.Immediate,
                0d,
                Array.Empty<double>(),
                new[]
                {
                    new LottieAnimatorCondition(
                        LottieAnimatorGuardKind.Event,
                        input,
                        LottieAnimatorComparison.Equal,
                        null)
                });
            return transition;
        }

        private static LottieAnimatorParameter NumericInput(string name, double value)
        {
            var input = new LottieAnimatorParameter(name, name, LottieAnimatorParameterType.Numeric);
            input.SetDotLottieDefault(value);
            return input;
        }

        private static LottieAnimatorParameter BooleanInput(string name, bool value)
        {
            var input = new LottieAnimatorParameter(name, name, LottieAnimatorParameterType.Boolean);
            input.SetDefault(value);
            return input;
        }

        private static LottieAnimatorInteraction CompletionInteraction(
            LottieAnimatorInteractionType type,
            string state,
            string customEvent)
        {
            return new LottieAnimatorInteraction(
                type,
                false,
                string.Empty,
                state,
                new[] { CustomEventAction(customEvent) });
        }

        internal static LottieAnimatorAction CustomEventAction(string value)
        {
            return new LottieAnimatorAction(
                LottieAnimatorActionType.FireCustomEvent,
                string.Empty,
                true,
                StringOperand(value),
                null,
                string.Empty);
        }

        private static LottieAnimatorOperand NumericOperand(double value)
        {
            return new LottieAnimatorOperand(
                LottieAnimatorOperandKind.NumericLiteral,
                value,
                string.Empty,
                false,
                string.Empty);
        }

        private static LottieAnimatorOperand BooleanOperand(bool value)
        {
            return new LottieAnimatorOperand(
                LottieAnimatorOperandKind.BooleanLiteral,
                0d,
                string.Empty,
                value,
                string.Empty);
        }

        internal static LottieAnimatorOperand StringOperand(string value)
        {
            return new LottieAnimatorOperand(
                LottieAnimatorOperandKind.StringLiteral,
                0d,
                value,
                false,
                string.Empty);
        }

        private static float DotLottieInitialNormalized(LottieAnimatorPlaybackMode mode)
        {
            return mode == LottieAnimatorPlaybackMode.Reverse ||
                   mode == LottieAnimatorPlaybackMode.ReverseBounce
                ? 1f
                : 0f;
        }

        internal static LottieAsset CreateMotion(
            string id,
            LottieMarker[] markers = null,
            bool includeNightTheme = false)
        {
            LottieAsset source = GoldenTestAsset.LoadValid(out _);
            var motion = ScriptableObject.CreateInstance<LottieAsset>();
            motion.name = id;
            byte[] baked = source.BakedIr.ToArray();
            byte[] json = source.SourceJsonUtf8.ToArray();
            motion.SetImportedData(
                id,
                id,
                "5.12.1",
                32,
                32,
                10f,
                0f,
                10f,
                RenderPath.Mesh,
                LottieFeature.None,
                string.Empty,
                string.Empty,
                baked,
                json,
                markers ?? Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                string.Empty,
                includeNightTheme
                    ? new[]
                    {
                        new LottieTheme(
                            "night",
                            (byte[])baked.Clone(),
                            (byte[])json.Clone())
                    }
                    : Array.Empty<LottieTheme>());
            return motion;
        }

        internal static void Destroy(
            LottieRenderer renderer,
            LottieAnimatorController controller,
            params Object[] assets)
        {
            if (renderer != null)
                Object.Destroy(renderer.gameObject);
            if (controller != null)
                Object.Destroy(controller);
            for (var index = 0; index < assets.Length; index++)
            {
                if (assets[index] != null)
                    Object.Destroy(assets[index]);
            }
        }
    }
}
#endif
