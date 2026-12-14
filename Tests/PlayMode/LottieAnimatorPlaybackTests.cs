#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieAnimatorPlaybackTests
    {
        [OneTimeTearDown]
        public void DeleteGeneratedGoldenFixture()
        {
            GoldenTestAsset.DeleteGeneratedFixture();
        }

        [UnityTest]
        public IEnumerator StateEntryAppliesMotionLoopAndPublicHashParameterApis()
        {
            LottieAsset source = GoldenTestAsset.LoadValid(out _);
            LottieAsset idleMotion = CreateManagedMotion(source, "idle", "Idle Motion");
            LottieAsset runningMotion = CreateManagedMotion(source, "running", "Running Motion");
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            var gameObject = new GameObject("Lottie Animator state entry test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            try
            {
                LottieAnimatorState idle = AddState(controller, idleMotion, "Idle");
                LottieAnimatorState running = AddState(controller, runningMotion, "Running");
                Assert.That(
                    controller.SetStatePlayback(idle.Id, 1f, LottieLoopMode.Once),
                    Is.True);
                Assert.That(
                    controller.SetStatePlayback(running.Id, 1.5f, LottieLoopMode.PingPong),
                    Is.True);
                LottieAnimatorParameter speed = AddParameter(
                    controller,
                    LottieAnimatorParameterType.Float,
                    "Blend Speed");
                LottieAnimatorParameter count = AddParameter(
                    controller,
                    LottieAnimatorParameterType.Integer,
                    "Count");
                LottieAnimatorParameter ready = AddParameter(
                    controller,
                    LottieAnimatorParameterType.Bool,
                    "Ready");
                Assert.That(controller.SetParameterDefault(speed.Id, 0.5f), Is.True);
                Assert.That(controller.SetParameterDefault(count.Id, 2), Is.True);
                Assert.That(controller.SetParameterDefault(ready.Id, true), Is.True);

                var reachedStates = new List<string>();
                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Controller = controller;
                renderer.StateChanged += OnStateChanged;
                gameObject.SetActive(true);

                Assert.That(renderer.CurrentState, Is.SameAs(idle));
                Assert.That(renderer.Asset, Is.SameAs(idleMotion));
                Assert.That(renderer.LoopMode, Is.EqualTo(LottieLoopMode.Once));
                Assert.That(renderer.IsPlaying, Is.False);
                Assert.That(renderer.HasState("Running"), Is.True);
                int runningHash = LottieRenderer.StringToHash("Running");
                Assert.That(renderer.HasState(runningHash), Is.True);
                Assert.That(renderer.IsInState("Idle"), Is.True);
                Assert.That(reachedStates, Is.EqualTo(new[] { "Idle" }));

                Assert.That(renderer.TryGetFloat("Blend Speed", out float floatValue), Is.True);
                Assert.That(floatValue, Is.EqualTo(0.5f));
                Assert.That(renderer.TryGetInteger("Count", out int integerValue), Is.True);
                Assert.That(integerValue, Is.EqualTo(2));
                Assert.That(renderer.TryGetBool("Ready", out bool boolValue), Is.True);
                Assert.That(boolValue, Is.True);
                Assert.That(renderer.SetFloat(LottieRenderer.StringToHash("Blend Speed"), 2f), Is.True);
                Assert.That(renderer.SetInteger("Count", 7), Is.True);
                Assert.That(renderer.SetBool(LottieRenderer.StringToHash("Ready"), false), Is.True);
                Assert.That(renderer.SetBool("Count", true), Is.False);
                Assert.That(renderer.SetFloat("Missing", 1f), Is.False);

                Assert.That(renderer.Play(runningHash, 0.25f), Is.True);
                Assert.That(renderer.CurrentState, Is.SameAs(running));
                Assert.That(renderer.Asset, Is.SameAs(runningMotion));
                Assert.That(renderer.LoopMode, Is.EqualTo(LottieLoopMode.PingPong));
                Assert.That(renderer.NormalizedTime, Is.EqualTo(0.25f).Within(0.00001f));
                Assert.That(renderer.IsPlaying, Is.True);
                Assert.That(renderer.IsInState(runningHash), Is.True);
                Assert.That(renderer.Play("Missing"), Is.False);
                Assert.That(renderer.CurrentState, Is.SameAs(running));
                Assert.That(reachedStates, Is.EqualTo(new[] { "Idle", "Running" }));

                renderer.StateChanged -= OnStateChanged;

                void OnStateChanged(LottieAnimatorState state)
                {
                    reachedStates.Add(state.Name);
                }
            }
            finally
            {
                Object.Destroy(gameObject);
                Object.Destroy(controller);
                Object.Destroy(idleMotion);
                Object.Destroy(runningMotion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ExitTimeTransitionAndReentrantStateEventLeaveTheLastRequestAuthoritative()
        {
            LottieAsset source = GoldenTestAsset.LoadValid(out _);
            LottieAsset idleMotion = CreateManagedMotion(source, "exit-idle", "Exit Idle");
            LottieAsset intermediateMotion = CreateManagedMotion(source, "intermediate", "Intermediate");
            LottieAsset finalMotion = CreateManagedMotion(source, "final", "Final");
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            var gameObject = new GameObject("Lottie Animator exit-time reentrancy test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            try
            {
                LottieAnimatorState idle = AddState(controller, idleMotion, "Idle");
                LottieAnimatorState intermediate =
                    AddState(controller, intermediateMotion, "Intermediate");
                LottieAnimatorState final = AddState(controller, finalMotion, "Final");
                Assert.That(controller.SetStatePlayback(idle.Id, 1f, LottieLoopMode.Once), Is.True);
                Assert.That(
                    controller.SetStatePlayback(intermediate.Id, 1f, LottieLoopMode.Loop),
                    Is.True);
                Assert.That(
                    controller.SetStatePlayback(final.Id, 1f, LottieLoopMode.PingPong),
                    Is.True);
                LottieAnimatorTransition transition =
                    controller.AddTransition(idle.Id, intermediate.Id);
                Assert.That(controller.SetTransitionTiming(transition.Id, true, 0.5f), Is.True);

                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Controller = controller;
                gameObject.SetActive(true);
                var reachedStates = new List<string>();
                renderer.StateChanged += OnStateChanged;
                Assert.That(renderer.Play("Idle"), Is.True);
                reachedStates.Clear();

                renderer.Advance(0.49f);
                Assert.That(renderer.CurrentState, Is.SameAs(idle));
                renderer.Advance(0.02f);

                Assert.That(renderer.CurrentState, Is.SameAs(final));
                Assert.That(renderer.Asset, Is.SameAs(finalMotion));
                Assert.That(renderer.LoopMode, Is.EqualTo(LottieLoopMode.PingPong));
                Assert.That(renderer.IsPlaying, Is.True);
                Assert.That(reachedStates, Is.EqualTo(new[] { "Intermediate", "Final" }));
                renderer.StateChanged -= OnStateChanged;

                void OnStateChanged(LottieAnimatorState state)
                {
                    reachedStates.Add(state.Name);
                    if (state == intermediate)
                        Assert.That(renderer.Play("Final"), Is.True);
                }
            }
            finally
            {
                Object.Destroy(gameObject);
                Object.Destroy(controller);
                Object.Destroy(idleMotion);
                Object.Destroy(intermediateMotion);
                Object.Destroy(finalMotion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator TriggerTransitionsConsumeOnceAndIdleEvaluationAllocatesNothing()
        {
            LottieAsset source = GoldenTestAsset.LoadValid(out _);
            LottieAsset idleMotion = CreateManagedMotion(source, "trigger-idle", "Trigger Idle");
            LottieAsset armedMotion = CreateManagedMotion(source, "armed", "Armed");
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            var gameObject = new GameObject("Lottie Animator trigger test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            try
            {
                LottieAnimatorState idle = AddState(controller, idleMotion, "Idle");
                LottieAnimatorState armed = AddState(controller, armedMotion, "Armed");
                LottieAnimatorParameter trigger = AddParameter(
                    controller,
                    LottieAnimatorParameterType.Trigger,
                    "Fire");
                LottieAnimatorTransition arm = controller.AddTransition(idle.Id, armed.Id);
                LottieAnimatorTransition disarm = controller.AddTransition(armed.Id, idle.Id);
                Assert.That(controller.SetTransitionTiming(arm.Id, false, 0f), Is.True);
                Assert.That(controller.SetTransitionTiming(disarm.Id, false, 0f), Is.True);
                Assert.That(controller.AddCondition(arm.Id, trigger.Id), Is.True);
                Assert.That(controller.AddCondition(disarm.Id, trigger.Id), Is.True);

                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Controller = controller;
                gameObject.SetActive(true);
                int triggerHash = LottieRenderer.StringToHash("Fire");
                Assert.That(renderer.Play("Idle"), Is.True);

                Assert.That(renderer.SetTrigger(triggerHash), Is.True);
                renderer.Advance(0f);
                Assert.That(renderer.CurrentState, Is.SameAs(armed));
                renderer.Advance(0f);
                Assert.That(renderer.CurrentState, Is.SameAs(armed));
                Assert.That(renderer.SetTrigger("Fire"), Is.True);
                renderer.Advance(0f);
                Assert.That(renderer.CurrentState, Is.SameAs(idle));

                for (var iteration = 0; iteration < 100; iteration++)
                    renderer.Advance(0f);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (var iteration = 0; iteration < 10000; iteration++)
                    renderer.Advance(0f);
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

                Assert.That(renderer.CurrentState, Is.SameAs(idle));
                Assert.That(renderer.SetTrigger("Missing"), Is.False);
                Assert.That(renderer.ResetTrigger("Missing"), Is.False);
                LottieGcAccounting.AssertZeroAllocations(
                    allocated,
                    "Warmed animator advancement allocated managed memory.");
            }
            finally
            {
                Object.Destroy(gameObject);
                Object.Destroy(controller);
                Object.Destroy(idleMotion);
                Object.Destroy(armedMotion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator NaturalOnceCompletionKeepsConditionsLiveButPauseSuspendsThem()
        {
            LottieAsset source = GoldenTestAsset.LoadValid(out _);
            LottieAsset onceMotion = CreateManagedMotion(source, "once", "Once");
            LottieAsset completeMotion = CreateManagedMotion(source, "complete", "Complete");
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            var gameObject = new GameObject("Lottie Animator completion ownership test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            try
            {
                LottieAnimatorState once = AddState(controller, onceMotion, "Once");
                LottieAnimatorState complete = AddState(controller, completeMotion, "Complete");
                Assert.That(controller.SetStatePlayback(once.Id, 1f, LottieLoopMode.Once), Is.True);
                LottieAnimatorParameter trigger = AddParameter(
                    controller,
                    LottieAnimatorParameterType.Trigger,
                    "Complete Now");
                LottieAnimatorTransition transition = controller.AddTransition(once.Id, complete.Id);
                Assert.That(controller.SetTransitionTiming(transition.Id, true, 0.9f), Is.True);
                Assert.That(controller.AddCondition(transition.Id, trigger.Id), Is.True);

                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Controller = controller;
                gameObject.SetActive(true);
                Assert.That(renderer.Play("Once"), Is.True);
                renderer.Advance(2f);
                Assert.That(renderer.IsPlaying, Is.False);
                Assert.That(renderer.CurrentState, Is.SameAs(once));

                Assert.That(renderer.SetTrigger("Complete Now"), Is.True);
                yield return null;
                Assert.That(renderer.CurrentState, Is.SameAs(complete));

                Assert.That(renderer.Play("Once"), Is.True);
                renderer.Pause();
                Assert.That(renderer.SetTrigger("Complete Now"), Is.True);
                yield return null;
                Assert.That(renderer.CurrentState, Is.SameAs(once));
                Assert.That(renderer.ResetTrigger("Complete Now"), Is.True);
            }
            finally
            {
                Object.Destroy(gameObject);
                Object.Destroy(controller);
                Object.Destroy(onceMotion);
                Object.Destroy(completeMotion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator TriggerIsRetainedWhenDestinationEntryFails()
        {
            LottieAsset source = GoldenTestAsset.LoadValid(out _);
            LottieAsset idleMotion = CreateManagedMotion(source, "failure-idle", "Failure Idle");
            LottieAsset failingMotion = CreateManagedMotion(source, "failing", "Failing");
            LottieAsset replacementMotion = CreateManagedMotion(source, "replacement", "Replacement");
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            var gameObject = new GameObject("Lottie Animator trigger commit test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            try
            {
                LottieAnimatorState idle = AddState(controller, idleMotion, "Idle");
                LottieAnimatorState destination = AddState(controller, failingMotion, "Destination");
                LottieAnimatorParameter trigger = AddParameter(
                    controller,
                    LottieAnimatorParameterType.Trigger,
                    "Go");
                LottieAnimatorTransition transition =
                    controller.AddTransition(idle.Id, destination.Id);
                Assert.That(controller.SetTransitionTiming(transition.Id, false, 0f), Is.True);
                Assert.That(controller.AddCondition(transition.Id, trigger.Id), Is.True);

                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Controller = controller;
                gameObject.SetActive(true);
                Assert.That(renderer.CurrentState, Is.SameAs(idle));
                Assert.That(renderer.Play("Idle"), Is.True);
                Assert.That(renderer.SetTrigger("Go"), Is.True);

                Object.DestroyImmediate(failingMotion);
                failingMotion = null;
                renderer.Advance(0f);
                Assert.That(renderer.CurrentState, Is.SameAs(idle));

                destination.SetMotion(replacementMotion);
                renderer.Advance(0f);
                Assert.That(renderer.CurrentState, Is.SameAs(destination));
                Assert.That(renderer.Asset, Is.SameAs(replacementMotion));
            }
            finally
            {
                Object.Destroy(gameObject);
                Object.Destroy(controller);
                Object.Destroy(idleMotion);
                if (failingMotion != null)
                    Object.Destroy(failingMotion);
                Object.Destroy(replacementMotion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ActiveControllerSwapAndDirectAssetModeHaveOnePlaybackOwner()
        {
            LottieAsset source = GoldenTestAsset.LoadValid(out _);
            LottieAsset firstMotion = CreateManagedMotion(source, "active-first", "Active First");
            LottieAsset secondMotion = CreateManagedMotion(source, "active-second", "Active Second");
            var firstController = ScriptableObject.CreateInstance<LottieAnimatorController>();
            var secondController = ScriptableObject.CreateInstance<LottieAnimatorController>();
            var gameObject = new GameObject("Lottie Animator active controller swap test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            try
            {
                LottieAnimatorState first = AddState(firstController, firstMotion, "First");
                LottieAnimatorState second = AddState(secondController, secondMotion, "Second");
                Assert.That(
                    secondController.SetStatePlayback(second.Id, 3f, LottieLoopMode.Loop),
                    Is.True);

                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Speed = 2f;
                renderer.Controller = firstController;
                Assert.That(renderer.CurrentState, Is.SameAs(first));
                Assert.That(renderer.IsPlaying, Is.False);

                Assert.That(renderer.Play("First"), Is.True);
                renderer.Controller = secondController;
                Assert.That(renderer.CurrentState, Is.SameAs(second));
                Assert.That(renderer.Asset, Is.SameAs(secondMotion));
                Assert.That(renderer.IsPlaying, Is.True);

                renderer.Advance(0.2f);
                Assert.That(
                    renderer.TimeSeconds,
                    Is.EqualTo(0.2f).Within(0.00001f),
                    "Manual Advance must remain an explicit timeline delta, independent of state and renderer Speed.");

                renderer.LoopMode = LottieLoopMode.Once;
                Assert.That(
                    renderer.LoopMode,
                    Is.EqualTo(LottieLoopMode.Loop),
                    "The active state's loop mode owns controller playback.");

                renderer.Asset = secondMotion;
                Assert.That(renderer.Controller, Is.Null);
                Assert.That(renderer.CurrentState, Is.Null);
                Assert.That(renderer.IsPlaying, Is.False);
                Assert.That(renderer.Asset, Is.SameAs(secondMotion));
                renderer.LoopMode = LottieLoopMode.Once;
                Assert.That(renderer.LoopMode, Is.EqualTo(LottieLoopMode.Once));

                renderer.Controller = firstController;
                Assert.That(renderer.CurrentState, Is.SameAs(first));
                renderer.Controller = null;
                Assert.That(renderer.Controller, Is.Null);
                Assert.That(renderer.CurrentState, Is.Null);
                Assert.That(renderer.IsPlaying, Is.False);
                Assert.That(renderer.Asset, Is.SameAs(firstMotion));

                renderer.Asset = secondMotion;
                Assert.That(renderer.Controller, Is.Null);
                Assert.That(renderer.Asset, Is.SameAs(secondMotion));
                Assert.That(renderer.CurrentState, Is.Null);
            }
            finally
            {
                Object.Destroy(gameObject);
                Object.Destroy(firstController);
                Object.Destroy(secondController);
                Object.Destroy(firstMotion);
                Object.Destroy(secondMotion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator InspectorSerializationClearsControllerRuntimeAndPreparesDirectAsset()
        {
            LottieAsset source = GoldenTestAsset.LoadValid(out _);
            LottieAsset stateMotion = CreateManagedMotion(source, "serialized-state", "Serialized State");
            LottieAsset directMotion = CreateManagedMotion(source, "serialized-direct", "Serialized Direct");
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            var gameObject = new GameObject("Lottie Animator serialized ownership test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            bool validationCycleCompleted = false;
            void MarkValidationCycleCompleted() => validationCycleCompleted = true;
            try
            {
                LottieAnimatorState state = AddState(controller, stateMotion, "State");
                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Controller = controller;
                Assert.That(renderer.Play("State"), Is.True);
                renderer.Advance(0.4f);
                Assert.That(renderer.CurrentState, Is.SameAs(state));

                var serialized = new SerializedObject(renderer);
                serialized.FindProperty("controller").objectReferenceValue = null;
                Assert.That(serialized.ApplyModifiedProperties(), Is.True);
                EditorApplication.delayCall += MarkValidationCycleCompleted;
                double validationDeadline = EditorApplication.timeSinceStartup + 5d;
                while (!validationCycleCompleted &&
                       EditorApplication.timeSinceStartup < validationDeadline)
                    yield return null;
                Assert.That(validationCycleCompleted, Is.True, "The editor validation callback did not run.");
                Assert.That(renderer.Controller, Is.Null);
                Assert.That(renderer.CurrentState, Is.Null);
                Assert.That(renderer.IsPlaying, Is.False);
                Assert.That(renderer.Asset, Is.SameAs(stateMotion));
                Assert.That(renderer.TimeSeconds, Is.Zero.Within(0.00001f));

                validationCycleCompleted = false;
                serialized.Update();
                serialized.FindProperty("asset").objectReferenceValue = directMotion;
                Assert.That(serialized.ApplyModifiedProperties(), Is.True);
                EditorApplication.delayCall += MarkValidationCycleCompleted;
                validationDeadline = EditorApplication.timeSinceStartup + 5d;
                while (!validationCycleCompleted &&
                       EditorApplication.timeSinceStartup < validationDeadline)
                    yield return null;
                Assert.That(validationCycleCompleted, Is.True, "The editor validation callback did not run.");
                Assert.That(renderer.Asset, Is.SameAs(directMotion));
                Assert.That(renderer.CurrentState, Is.Null);
                Assert.That(renderer.IsPlaying, Is.False);
                Assert.That(renderer.TimeSeconds, Is.Zero.Within(0.00001f));
                Assert.That(renderer.VertexCount, Is.GreaterThan(0));
            }
            finally
            {
                EditorApplication.delayCall -= MarkValidationCycleCompleted;
                Object.Destroy(gameObject);
                Object.Destroy(controller);
                Object.Destroy(stateMotion);
                Object.Destroy(directMotion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator InactiveParametersAndRequestedStateSurviveEnable()
        {
            LottieAsset source = GoldenTestAsset.LoadValid(out _);
            LottieAsset idleMotion = CreateManagedMotion(source, "inactive-idle", "Inactive Idle");
            LottieAsset runningMotion =
                CreateManagedMotion(source, "inactive-running", "Inactive Running");
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            var gameObject = new GameObject("Lottie Animator inactive setup test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            try
            {
                LottieAnimatorState idle = AddState(controller, idleMotion, "Idle");
                LottieAnimatorState running = AddState(controller, runningMotion, "Running");
                AddParameter(controller, LottieAnimatorParameterType.Bool, "Ready");

                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Controller = controller;
                Assert.That(renderer.SetBool("Ready", true), Is.True);
                Assert.That(renderer.TryGetBool("Ready", out bool ready), Is.True);
                Assert.That(ready, Is.True);
                renderer.Play();
                Assert.That(renderer.IsStateMachineRunning, Is.False);

                gameObject.SetActive(true);
                Assert.That(renderer.CurrentState, Is.SameAs(idle));
                Assert.That(renderer.TryGetBool("Ready", out ready), Is.True);
                Assert.That(ready, Is.True);
                Assert.That(renderer.IsPlaying, Is.True);
                Assert.That(renderer.IsStateMachineRunning, Is.True);

                gameObject.SetActive(false);
                Assert.That(renderer.SetBool("Ready", true), Is.True);
                var stateChanges = 0;
                renderer.StateChanged += OnStateChanged;
                Assert.That(renderer.Play("Running", 0.25f), Is.True);
                Assert.That(renderer.CurrentState, Is.SameAs(running));
                Assert.That(renderer.Asset, Is.SameAs(runningMotion));
                Assert.That(renderer.NormalizedTime, Is.EqualTo(0.25f).Within(0.00001f));
                Assert.That(renderer.IsPlaying, Is.False);
                Assert.That(renderer.IsStateMachineRunning, Is.False);
                Assert.That(stateChanges, Is.EqualTo(1));

                gameObject.SetActive(true);
                Assert.That(renderer.CurrentState, Is.SameAs(running));
                Assert.That(renderer.NormalizedTime, Is.EqualTo(0.25f).Within(0.00001f));
                Assert.That(renderer.TryGetBool("Ready", out ready), Is.True);
                Assert.That(ready, Is.True);
                Assert.That(renderer.IsPlaying, Is.True);
                Assert.That(renderer.IsStateMachineRunning, Is.True);
                Assert.That(stateChanges, Is.EqualTo(1));
                renderer.StateChanged -= OnStateChanged;

                void OnStateChanged(LottieAnimatorState _)
                {
                    stateChanges++;
                }
            }
            finally
            {
                Object.Destroy(gameObject);
                Object.Destroy(controller);
                Object.Destroy(idleMotion);
                Object.Destroy(runningMotion);
            }
            yield return null;
        }

        private static LottieAsset CreateManagedMotion(
            LottieAsset source,
            string animationId,
            string animationName)
        {
            var motion = ScriptableObject.CreateInstance<LottieAsset>();
            motion.name = animationName;
            motion.SetImportedData(
                animationId,
                animationName,
                source.SourceVersion,
                source.Width,
                source.Height,
                10f,
                0f,
                10f,
                RenderPath.Mesh,
                LottieFeature.None,
                "Animator PlayMode test motion",
                string.Empty,
                source.BakedIr.ToArray(),
                source.SourceJsonUtf8.ToArray(),
                Array.Empty<LottieMarker>());
            return motion;
        }

        private static LottieAnimatorState AddState(
            LottieAnimatorController controller,
            LottieAsset motion,
            string name)
        {
            LottieAnimatorState state = controller.AddState(motion, Vector2.zero);
            if (!string.Equals(state.Name, name, StringComparison.Ordinal))
                Assert.That(controller.TryRenameState(state.Id, name), Is.True);
            return state;
        }

        private static LottieAnimatorParameter AddParameter(
            LottieAnimatorController controller,
            LottieAnimatorParameterType type,
            string name)
        {
            LottieAnimatorParameter parameter = controller.AddParameter(type);
            if (!string.Equals(parameter.Name, name, StringComparison.Ordinal))
                Assert.That(controller.TryRenameParameter(parameter.Id, name), Is.True);
            return parameter;
        }
    }
}
#endif
