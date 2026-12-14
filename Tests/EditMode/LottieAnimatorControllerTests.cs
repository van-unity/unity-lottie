using System;
using System.Collections.Generic;
using BabyCheese.Lottie.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieAnimatorControllerTests
    {
        private readonly List<Object> createdObjects = new List<Object>();

        [TearDown]
        public void DestroyCreatedObjects()
        {
            for (var index = createdObjects.Count - 1; index >= 0; index--)
            {
                if (createdObjects[index] != null)
                    Object.DestroyImmediate(createdObjects[index]);
            }
            createdObjects.Clear();
        }

        [Test]
        public void RemovingStatesAndParametersRepairsOwnedGraphReferences()
        {
            LottieAsset motion = CreateMotion("Shared Motion", new Color32(210, 80, 40, 255));
            LottieAnimatorController controller = CreateController();
            LottieAnimatorState idle = AddState(controller, motion, "Idle");
            LottieAnimatorState selectedDefault = AddState(controller, motion, "Selected Default");
            LottieAnimatorState survivor = AddState(controller, motion, "Survivor");
            Assert.That(controller.SetDefaultState(selectedDefault.Id), Is.True);

            LottieAnimatorTransition removedLocal =
                controller.AddTransition(selectedDefault.Id, survivor.Id);
            LottieAnimatorTransition removedAny = controller.AddTransition(string.Empty, selectedDefault.Id);
            LottieAnimatorTransition retained = controller.AddTransition(idle.Id, survivor.Id);
            LottieAnimatorParameter gate = AddParameter(
                controller,
                LottieAnimatorParameterType.Bool,
                "Gate");
            Assert.That(controller.AddCondition(retained.Id, gate.Id), Is.True);

            Assert.That(controller.RemoveState(selectedDefault.Id), Is.True);

            Assert.That(controller.DefaultState, Is.SameAs(idle));
            Assert.That(controller.Transitions.Length, Is.EqualTo(1));
            Assert.That(controller.Transitions[0], Is.SameAs(retained));
            Assert.That(controller.FindTransitionById(removedLocal.Id), Is.Null);
            Assert.That(controller.FindTransitionById(removedAny.Id), Is.Null);

            Assert.That(controller.RemoveParameter(gate.Id), Is.True);
            Assert.That(retained.Conditions.Length, Is.Zero);
            Assert.That(controller.TryValidate(out string failure), Is.True, failure);

            Assert.That(controller.RemoveState(idle.Id), Is.True);
            Assert.That(controller.DefaultState, Is.SameAs(survivor));
            Assert.That(controller.RemoveState(survivor.Id), Is.True);
            Assert.That(controller.DefaultState, Is.Null);
            Assert.That(controller.DefaultStateId, Is.Empty);
            Assert.That(controller.TryValidate(out failure), Is.False);
            StringAssert.Contains("no states", failure);
            Assert.That(controller.RemoveState("missing"), Is.False);
        }

        [Test]
        public void RuntimeParameterDefaultsAndHashOverloadsRespectDeclaredTypes()
        {
            LottieAnimatorController controller = CreateValidController();
            LottieAnimatorParameter speed = AddParameter(
                controller,
                LottieAnimatorParameterType.Float,
                "Speed");
            LottieAnimatorParameter count = AddParameter(
                controller,
                LottieAnimatorParameterType.Integer,
                "Count");
            LottieAnimatorParameter ready = AddParameter(
                controller,
                LottieAnimatorParameterType.Bool,
                "Ready");
            LottieAnimatorParameter fire = AddParameter(
                controller,
                LottieAnimatorParameterType.Trigger,
                "Fire");
            Assert.That(controller.SetParameterDefault(speed.Id, 0.25f), Is.True);
            Assert.That(controller.SetParameterDefault(count.Id, 3), Is.True);
            Assert.That(controller.SetParameterDefault(ready.Id, true), Is.True);
            Assert.That(controller.TryValidate(out string failure), Is.True, failure);

            var runtime = new LottieAnimatorRuntime(controller);
            int speedHash = LottieAnimatorController.StringToHash("Speed");
            int countHash = LottieRenderer.StringToHash("Count");
            int readyHash = LottieAnimatorController.StringToHash("Ready");
            int fireHash = LottieRenderer.StringToHash("Fire");

            Assert.That(speed.NameHash, Is.EqualTo(speedHash));
            Assert.That(LottieRenderer.StringToHash("Speed"), Is.EqualTo(speedHash));
            Assert.That(LottieAnimatorController.StringToHash(null), Is.Zero);
            Assert.That(runtime.TryGetFloat(speedHash, out float floatValue), Is.True);
            Assert.That(floatValue, Is.EqualTo(0.25f));
            Assert.That(runtime.TryGetInteger(countHash, out int integerValue), Is.True);
            Assert.That(integerValue, Is.EqualTo(3));
            Assert.That(runtime.TryGetBool(readyHash, out bool boolValue), Is.True);
            Assert.That(boolValue, Is.True);

            Assert.That(runtime.SetFloat(speedHash, -1.5f), Is.True);
            Assert.That(runtime.SetInteger("Count", 9), Is.True);
            Assert.That(runtime.SetBool(readyHash, false), Is.True);
            Assert.That(runtime.SetTrigger(fireHash), Is.True);
            Assert.That(runtime.ResetTrigger("Fire"), Is.True);
            Assert.That(runtime.TryGetFloat("Speed", out floatValue), Is.True);
            Assert.That(floatValue, Is.EqualTo(-1.5f));
            Assert.That(runtime.TryGetInteger(countHash, out integerValue), Is.True);
            Assert.That(integerValue, Is.EqualTo(9));
            Assert.That(runtime.TryGetBool("Ready", out boolValue), Is.True);
            Assert.That(boolValue, Is.False);

            Assert.That(runtime.SetFloat("Count", 1f), Is.False);
            Assert.That(runtime.SetInteger(speedHash, 1), Is.False);
            Assert.That(runtime.SetBool(fireHash, true), Is.False);
            Assert.That(runtime.SetTrigger(readyHash), Is.False);
            Assert.That(runtime.SetFloat(speedHash, float.NaN), Is.False);
            Assert.That(runtime.TryGetFloat("Missing", out floatValue), Is.False);
            Assert.That(floatValue, Is.Zero);
            Assert.That(runtime.TryGetInteger("Missing", out integerValue), Is.False);
            Assert.That(integerValue, Is.Zero);
            Assert.That(runtime.TryGetBool("Missing", out boolValue), Is.False);
            Assert.That(boolValue, Is.False);
        }

        [Test]
        public void TypedConditionsRequireEveryDeclaredParameterMode()
        {
            LottieAnimatorController controller = CreateController();
            LottieAsset motion = CreateMotion("Conditions", new Color32(50, 180, 90, 255));
            LottieAnimatorState idle = AddState(controller, motion, "Idle");
            LottieAnimatorState running = AddState(controller, motion, "Running");
            LottieAnimatorParameter speed = AddParameter(
                controller,
                LottieAnimatorParameterType.Float,
                "Speed");
            LottieAnimatorParameter count = AddParameter(
                controller,
                LottieAnimatorParameterType.Integer,
                "Count");
            LottieAnimatorParameter blocked = AddParameter(
                controller,
                LottieAnimatorParameterType.Bool,
                "Blocked");
            LottieAnimatorTransition transition = controller.AddTransition(idle.Id, running.Id);
            Assert.That(controller.SetTransitionTiming(transition.Id, false, 0f), Is.True);
            Assert.That(controller.AddCondition(transition.Id, speed.Id), Is.True);
            Assert.That(
                controller.SetCondition(
                    transition.Id,
                    0,
                    speed.Id,
                    LottieAnimatorConditionMode.Greater,
                    0.5f),
                Is.True);
            Assert.That(controller.AddCondition(transition.Id, count.Id), Is.True);
            Assert.That(
                controller.SetCondition(
                    transition.Id,
                    1,
                    count.Id,
                    LottieAnimatorConditionMode.Equals,
                    2f),
                Is.True);
            Assert.That(controller.AddCondition(transition.Id, blocked.Id), Is.True);
            Assert.That(
                controller.SetCondition(
                    transition.Id,
                    2,
                    blocked.Id,
                    LottieAnimatorConditionMode.IfNot,
                    0f),
                Is.True);

            var runtime = new LottieAnimatorRuntime(controller);
            Assert.That(TrySelectStationary(runtime, 0f, out _, out _), Is.False);
            Assert.That(runtime.SetFloat("Speed", 0.75f), Is.True);
            Assert.That(TrySelectStationary(runtime, 0f, out _, out _), Is.False);
            Assert.That(runtime.SetInteger("Count", 2), Is.True);

            Assert.That(
                TrySelectStationary(
                    runtime,
                    0f,
                    out LottieAnimatorState destination,
                    out _),
                Is.True);
            Assert.That(destination, Is.SameAs(running));
            Assert.That(runtime.SetBool("Blocked", true), Is.True);
            Assert.That(TrySelectStationary(runtime, 0f, out _, out _), Is.False);
        }

        [Test]
        public void AnyStateTransitionsWinBeforeLocalTransitionsInAuthoredOrder()
        {
            LottieAnimatorController controller = CreateController();
            LottieAsset motion = CreateMotion("Priority", new Color32(40, 100, 220, 255));
            LottieAnimatorState idle = AddState(controller, motion, "Idle");
            LottieAnimatorState firstAny = AddState(controller, motion, "First Any");
            LottieAnimatorState secondAny = AddState(controller, motion, "Second Any");
            LottieAnimatorParameter enabled = AddParameter(
                controller,
                LottieAnimatorParameterType.Bool,
                "Enabled");

            LottieAnimatorTransition local = controller.AddTransition(idle.Id, secondAny.Id);
            Assert.That(controller.SetTransitionTiming(local.Id, false, 0f), Is.True);
            Assert.That(controller.AddCondition(local.Id, enabled.Id), Is.True);
            LottieAnimatorTransition authoredFirstAny =
                controller.AddTransition(string.Empty, firstAny.Id);
            Assert.That(controller.AddCondition(authoredFirstAny.Id, enabled.Id), Is.True);
            LottieAnimatorTransition authoredSecondAny =
                controller.AddTransition(string.Empty, secondAny.Id);
            Assert.That(controller.AddCondition(authoredSecondAny.Id, enabled.Id), Is.True);

            var runtime = new LottieAnimatorRuntime(controller);
            Assert.That(runtime.SetBool("Enabled", true), Is.True);
            Assert.That(
                TrySelectStationary(
                    runtime,
                    0f,
                    out LottieAnimatorState destination,
                    out _),
                Is.True);
            Assert.That(destination, Is.SameAs(firstAny));

            Assert.That(controller.MoveTransition(authoredSecondAny.Id, -1), Is.True);
            runtime = new LottieAnimatorRuntime(controller);
            Assert.That(runtime.SetBool("Enabled", true), Is.True);
            Assert.That(
                TrySelectStationary(runtime, 0f, out destination, out _),
                Is.True);
            Assert.That(destination, Is.SameAs(secondAny));
        }

        [Test]
        public void TriggerRemainsArmedUntilASelectedTransitionConsumesIt()
        {
            LottieAnimatorController controller = CreateController();
            LottieAsset motion = CreateMotion("Trigger", new Color32(180, 60, 180, 255));
            LottieAnimatorState idle = AddState(controller, motion, "Idle");
            LottieAnimatorState fired = AddState(controller, motion, "Fired");
            LottieAnimatorParameter trigger = AddParameter(
                controller,
                LottieAnimatorParameterType.Trigger,
                "Fire");
            LottieAnimatorParameter gate = AddParameter(
                controller,
                LottieAnimatorParameterType.Bool,
                "Gate");
            LottieAnimatorTransition transition = controller.AddTransition(idle.Id, fired.Id);
            Assert.That(controller.SetTransitionTiming(transition.Id, false, 0f), Is.True);
            Assert.That(controller.AddCondition(transition.Id, trigger.Id), Is.True);
            Assert.That(controller.AddCondition(transition.Id, gate.Id), Is.True);

            var runtime = new LottieAnimatorRuntime(controller);
            Assert.That(runtime.SetTrigger("Fire"), Is.True);
            Assert.That(TrySelectStationary(runtime, 0f, out _, out _), Is.False);
            Assert.That(runtime.SetBool("Gate", true), Is.True);
            Assert.That(
                TrySelectStationary(
                    runtime,
                    0f,
                    out LottieAnimatorState destination,
                    out LottieAnimatorTransition selectedTransition),
                Is.True);
            Assert.That(destination, Is.SameAs(fired));
            runtime.CommitTransition(selectedTransition);
            Assert.That(TrySelectStationary(runtime, 0f, out _, out _), Is.False);

            Assert.That(runtime.SetTrigger("Fire"), Is.True);
            Assert.That(runtime.ResetTrigger("Fire"), Is.True);
            Assert.That(TrySelectStationary(runtime, 0f, out _, out _), Is.False);
        }

        [Test]
        public void ExitTimeAllowsThresholdAndCompletedLoopTransitions()
        {
            LottieAnimatorController controller = CreateController();
            LottieAsset motion = CreateMotion("Exit Time", new Color32(230, 180, 30, 255));
            LottieAnimatorState idle = AddState(controller, motion, "Idle");
            LottieAnimatorState complete = AddState(controller, motion, "Complete");
            LottieAnimatorTransition transition = controller.AddTransition(idle.Id, complete.Id);
            Assert.That(controller.SetTransitionTiming(transition.Id, true, 0.5f), Is.True);

            var runtime = new LottieAnimatorRuntime(controller);
            Assert.That(
                runtime.TrySelectTransition(
                    0f,
                    0.499f,
                    0.499f,
                    1f,
                    LottieLoopMode.Once,
                    true,
                    true,
                    out _,
                    out _),
                Is.False);
            Assert.That(
                runtime.TrySelectTransition(
                    0.499f,
                    0.5f,
                    0.001f,
                    1f,
                    LottieLoopMode.Once,
                    true,
                    true,
                    out LottieAnimatorState destination,
                    out _),
                Is.True);
            Assert.That(destination, Is.SameAs(complete));

            runtime = new LottieAnimatorRuntime(controller);
            Assert.That(
                runtime.TrySelectTransition(
                    0.9f,
                    0.1f,
                    0.2f,
                    1f,
                    LottieLoopMode.Loop,
                    true,
                    true,
                    out destination,
                    out _),
                Is.True);
            Assert.That(destination, Is.SameAs(complete));
        }

        [Test]
        public void ExitTimeRetainsReverseLoopEligibilityAcrossWrap()
        {
            LottieAnimatorController controller = CreateController();
            LottieAsset motion = CreateMotion("Reverse Exit Time", new Color32(30, 190, 140, 255));
            LottieAnimatorState idle = AddState(controller, motion, "Idle");
            LottieAnimatorState complete = AddState(controller, motion, "Complete");
            LottieAnimatorTransition transition = controller.AddTransition(idle.Id, complete.Id);
            Assert.That(controller.SetTransitionTiming(transition.Id, true, 0.5f), Is.True);

            var runtime = new LottieAnimatorRuntime(controller);
            Assert.That(
                runtime.TrySelectTransition(
                    0.1f,
                    0.9f,
                    -0.2f,
                    1f,
                    LottieLoopMode.Loop,
                    true,
                    false,
                    out LottieAnimatorState destination,
                    out _),
                Is.True);
            Assert.That(destination, Is.SameAs(complete));
        }

        [Test]
        public void ExitTimeUsesPingPongTraversalInsteadOfOnlyTheEndpoint()
        {
            LottieAnimatorController controller = CreateController();
            LottieAsset motion = CreateMotion("Ping Pong Exit Time", new Color32(80, 120, 240, 255));
            LottieAnimatorState idle = AddState(controller, motion, "Idle");
            LottieAnimatorState complete = AddState(controller, motion, "Complete");
            LottieAnimatorTransition transition = controller.AddTransition(idle.Id, complete.Id);
            Assert.That(controller.SetTransitionTiming(transition.Id, true, 0.5f), Is.True);

            var runtime = new LottieAnimatorRuntime(controller);
            Assert.That(
                runtime.TrySelectTransition(
                    0.1f,
                    0.2f,
                    0.1f,
                    1f,
                    LottieLoopMode.PingPong,
                    true,
                    true,
                    out _,
                    out _),
                Is.False);
            Assert.That(
                runtime.TrySelectTransition(
                    0.4f,
                    0.4f,
                    1.2f,
                    1f,
                    LottieLoopMode.PingPong,
                    true,
                    true,
                    out LottieAnimatorState destination,
                    out _),
                Is.True);
            Assert.That(destination, Is.SameAs(complete));
        }

        [Test]
        public void UndoCannotReuseARevisionHeldByTheLiveRuntime()
        {
            LottieAnimatorController controller = CreateValidController();
            LottieAnimatorState state = controller.DefaultState;
            var runtime = new LottieAnimatorRuntime(controller);
            int runtimeRevision = runtime.ControllerRevision;

            Undo.IncrementCurrentGroup();
            Undo.RecordObject(controller, "Rename state for revision test");
            Assert.That(controller.TryRenameState(state.Id, "Renamed"), Is.True);
            Undo.FlushUndoRecordObjects();
            int changedRevision = controller.Revision;
            Assert.That(changedRevision, Is.Not.EqualTo(runtimeRevision));

            Undo.PerformUndo();

            Assert.That(controller.DefaultState.Name, Is.Not.EqualTo("Renamed"));
            Assert.That(controller.Revision, Is.Not.EqualTo(runtimeRevision));
            Assert.That(controller.Revision, Is.Not.EqualTo(changedRevision));
        }

        [Test]
        public void ControllerGraphSurvivesAssetDatabaseRoundTrip()
        {
            const string motionPath = "Assets/__LottieAnimatorMotion.asset";
            const string controllerPath = "Assets/__LottieAnimatorController.asset";
            AssetDatabase.DeleteAsset(controllerPath);
            AssetDatabase.DeleteAsset(motionPath);

            try
            {
                LottieAsset motion = CreateMotion(
                    "Serialized Motion",
                    new Color32(90, 170, 230, 255));
                LottieAnimatorController controller = CreateController();
                LottieAnimatorState idle = AddState(controller, motion, "Idle");
                LottieAnimatorState active = AddState(controller, motion, "Active");
                Assert.That(
                    controller.SetStatePlayback(active.Id, 1.5f, LottieLoopMode.PingPong),
                    Is.True);
                Assert.That(
                    controller.SetStatePosition(active.Id, new Vector2(320f, 140f)),
                    Is.True);
                LottieAnimatorParameter ready = AddParameter(
                    controller,
                    LottieAnimatorParameterType.Bool,
                    "Ready");
                Assert.That(controller.SetParameterDefault(ready.Id, true), Is.True);
                LottieAnimatorTransition transition = controller.AddTransition(
                    idle.Id,
                    active.Id);
                Assert.That(controller.SetTransitionTiming(transition.Id, true, 0.6f), Is.True);
                Assert.That(controller.AddCondition(transition.Id, ready.Id), Is.True);

                AssetDatabase.CreateAsset(motion, motionPath);
                AssetDatabase.CreateAsset(controller, controllerPath);
                AssetDatabase.SaveAssets();
                Resources.UnloadAsset(controller);

                LottieAnimatorController loaded =
                    AssetDatabase.LoadAssetAtPath<LottieAnimatorController>(controllerPath);
                Assert.That(loaded, Is.Not.Null);
                Assert.That(loaded.TryValidate(out string failure), Is.True, failure);
                Assert.That(loaded.States.Length, Is.EqualTo(2));
                Assert.That(loaded.Parameters.Length, Is.EqualTo(1));
                Assert.That(loaded.Transitions.Length, Is.EqualTo(1));
                Assert.That(loaded.DefaultState.Name, Is.EqualTo("Idle"));
                Assert.That(loaded.States[1].Motion, Is.Not.Null);
                Assert.That(
                    loaded.States[1].Motion.AnimationName,
                    Is.EqualTo("Serialized Motion"));
                Assert.That(loaded.States[1].Speed, Is.EqualTo(1.5f));
                Assert.That(loaded.States[1].LoopMode, Is.EqualTo(LottieLoopMode.PingPong));
                Assert.That(loaded.States[1].Position, Is.EqualTo(new Vector2(320f, 140f)));
                Assert.That(loaded.Parameters[0].DefaultBool, Is.True);
                Assert.That(loaded.Transitions[0].ExitTime, Is.EqualTo(0.6f));
                Assert.That(loaded.Transitions[0].Conditions.Length, Is.EqualTo(1));
            }
            finally
            {
                AssetDatabase.DeleteAsset(controllerPath);
                AssetDatabase.DeleteAsset(motionPath);
            }
        }

        [Test]
        public void InvalidAuthoringNamesTypesAndNumbersReturnFalseWithoutMutation()
        {
            LottieAnimatorController controller = CreateController();
            LottieAsset motion = CreateMotion("Invalid Inputs", new Color32(120, 160, 200, 255));
            LottieAnimatorState idle = AddState(controller, motion, "Idle");
            LottieAnimatorState running = AddState(controller, motion, "Running");
            LottieAnimatorParameter floatParameter = AddParameter(
                controller,
                LottieAnimatorParameterType.Float,
                "Float Value");
            LottieAnimatorParameter boolParameter = AddParameter(
                controller,
                LottieAnimatorParameterType.Bool,
                "Bool Value");

            Assert.That(controller.TryRenameState(idle.Id, "   "), Is.False);
            Assert.That(controller.TryRenameState(running.Id, idle.Name), Is.False);
            Assert.That(running.Name, Is.EqualTo("Running"));
            Assert.That(controller.SetStatePlayback(idle.Id, float.NaN, LottieLoopMode.Once), Is.False);
            Assert.That(controller.SetStatePlayback(idle.Id, 1f, (LottieLoopMode)99), Is.False);
            Assert.That(controller.SetStatePosition(idle.Id, new Vector2(float.PositiveInfinity, 0f)), Is.False);
            Assert.That(controller.SetDefaultState("missing"), Is.False);
            Assert.That(controller.AddTransition("missing", running.Id), Is.Null);
            Assert.That(controller.AddTransition(idle.Id, "missing"), Is.Null);
            Assert.That(controller.TryRenameParameter(floatParameter.Id, ""), Is.False);
            Assert.That(
                controller.TryRenameParameter(boolParameter.Id, floatParameter.Name),
                Is.False);
            Assert.That(controller.SetParameterDefault(floatParameter.Id, true), Is.False);
            Assert.That(controller.SetParameterDefault(boolParameter.Id, 2f), Is.False);
            Assert.That(controller.SetParameterDefault(floatParameter.Id, float.NaN), Is.False);

            LottieAnimatorTransition transition = controller.AddTransition(idle.Id, running.Id);
            Assert.That(controller.AddCondition(transition.Id, floatParameter.Id), Is.True);
            Assert.That(
                controller.SetCondition(
                    transition.Id,
                    0,
                    floatParameter.Id,
                    LottieAnimatorConditionMode.If,
                    0f),
                Is.False);
            Assert.That(
                transition.Conditions[0].Mode,
                Is.EqualTo(LottieAnimatorConditionMode.Greater));
            Assert.That(controller.SetTransitionTiming(transition.Id, true, -0.1f), Is.False);
            Assert.That(controller.SetTransitionTiming(transition.Id, true, float.NaN), Is.False);
            Assert.That(controller.RemoveCondition(transition.Id, 2), Is.False);
            Assert.That(controller.TryValidate(out string failure), Is.True, failure);
        }

        [Test]
        public void SteadyStateConditionEvaluationAllocatesNoManagedMemory()
        {
            LottieAnimatorController controller = CreateController();
            LottieAsset motion = CreateMotion("Allocation", new Color32(70, 210, 210, 255));
            LottieAnimatorState idle = AddState(controller, motion, "Idle");
            LottieAnimatorState running = AddState(controller, motion, "Running");
            LottieAnimatorParameter speed = AddParameter(
                controller,
                LottieAnimatorParameterType.Float,
                "Speed");
            LottieAnimatorTransition transition = controller.AddTransition(idle.Id, running.Id);
            Assert.That(controller.SetTransitionTiming(transition.Id, false, 0f), Is.True);
            Assert.That(controller.AddCondition(transition.Id, speed.Id), Is.True);
            Assert.That(
                controller.SetCondition(
                    transition.Id,
                    0,
                    speed.Id,
                    LottieAnimatorConditionMode.Greater,
                    100f),
                Is.True);

            var runtime = new LottieAnimatorRuntime(controller);
            int speedHash = LottieAnimatorController.StringToHash("Speed");
            for (var iteration = 0; iteration < 100; iteration++)
            {
                runtime.SetFloat(speedHash, 0f);
                TrySelectStationary(runtime, 0.25f, out _, out _);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            var selected = false;
            for (var iteration = 0; iteration < 10000; iteration++)
            {
                if (!runtime.SetFloat(speedHash, 0f) ||
                    TrySelectStationary(runtime, 0.25f, out _, out _))
                {
                    selected = true;
                }
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(selected, Is.False);
            LottieGcAccounting.AssertZeroAllocations(
                allocated,
                "Warmed stationary transition selection allocated managed memory.");
        }

        private LottieAnimatorController CreateValidController()
        {
            LottieAnimatorController controller = CreateController();
            LottieAsset motion = CreateMotion("Valid Motion", new Color32(200, 100, 50, 255));
            AddState(controller, motion, "Idle");
            return controller;
        }

        private LottieAnimatorController CreateController()
        {
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            createdObjects.Add(controller);
            return controller;
        }

        private LottieAsset CreateMotion(string animationName, Color32 color)
        {
            var vertices = new[]
            {
                new Vector3(-0.5f, -0.5f),
                new Vector3(0.5f, -0.5f),
                new Vector3(0.5f, 0.5f),
                new Vector3(-0.5f, 0.5f)
            };
            var colors = new[] { color, color, color, color };
            byte[] baked = LottieBakedIrWriter.Write(new[]
            {
                new LottieBakedMeshFrame(
                    vertices,
                    colors,
                    new[] { 0, 2, 1, 0, 3, 2 },
                    new Bounds(Vector3.zero, new Vector3(1f, 1f, 0f)))
            });
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.name = animationName;
            asset.SetImportedData(
                animationName,
                animationName,
                "5.12.1",
                100,
                100,
                1f,
                0f,
                1f,
                RenderPath.Mesh,
                LottieFeature.None,
                "Animator test motion",
                string.Empty,
                baked,
                new byte[] { (byte)'{', (byte)'}' },
                Array.Empty<LottieMarker>());
            createdObjects.Add(asset);
            return asset;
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

        private static bool TrySelectStationary(
            LottieAnimatorRuntime runtime,
            float normalizedTime,
            out LottieAnimatorState destination,
            out LottieAnimatorTransition transition)
        {
            return runtime.TrySelectTransition(
                normalizedTime,
                normalizedTime,
                0f,
                1f,
                LottieLoopMode.Loop,
                true,
                true,
                out destination,
                out transition);
        }
    }
}
