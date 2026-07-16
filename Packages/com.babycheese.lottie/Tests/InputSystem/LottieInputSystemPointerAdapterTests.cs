#if UNITY_EDITOR && BABYCHEESE_LOTTIE_INPUT_SYSTEM
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace BabyCheese.Lottie.Tests.InputSystem
{
    public sealed class LottieInputSystemPointerAdapterTests
    {
        private const string MotionPath =
            "Assets/__LottieInputSystemPointerAdapterFixture.json";
        private const string MotionJson =
            "{\"v\":\"5.12.1\",\"nm\":\"Input System fixture\",\"fr\":30," +
            "\"ip\":0,\"op\":30,\"w\":32,\"h\":32,\"layers\":[{" +
            "\"ty\":4,\"ind\":1,\"ip\":0,\"op\":30,\"st\":0," +
            "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]},\"p\":{\"a\":0,\"k\":[0,0]}," +
            "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
            "\"o\":{\"a\":0,\"k\":100}},\"shapes\":[{" +
            "\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
            "\"s\":{\"a\":0,\"k\":[16,16]},\"r\":{\"a\":0,\"k\":0}},{" +
            "\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
            "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
        private static readonly Vector2 PointerCenter = new Vector2(50f, 50f);
        [OneTimeTearDown]
        public void DeleteGeneratedMotion()
        {
            AssetDatabase.DeleteAsset(MotionPath);
        }

        [UnityTest]
        public IEnumerator CanceledTouchDoesNotReleaseOrClickAndEndedTouchesReuseSlots()
        {
            Touchscreen touchscreen = null;
            LottieAnimatorController controller = null;
            GameObject rendererObject = null;
            GameObject cameraObject = null;
            LottieInputSystemPointerAdapter adapter = null;
            var events = new List<string>();
            try
            {
                touchscreen = UnityEngine.InputSystem.InputSystem.AddDevice<Touchscreen>();
                touchscreen.MakeCurrent();
                controller = CreateController();
                adapter = CreateRunningAdapter(
                    controller,
                    out LottieRenderer renderer,
                    out rendererObject,
                    out cameraObject);
                renderer.StateMachineCustomEvent += events.Add;
                Assert.That(renderer.StartStateMachine(), Is.True);
                AssertPointerProjection(renderer, cameraObject);

                SetTouch(touchscreen.touches[0], 1, TouchPhase.Began, PointerCenter);
                Route(adapter, touchscreen.touches[0].press, LottiePointerPhase.Down);
                Assert.That(ActivePointerCount(adapter), Is.EqualTo(1));
                Assert.That(events, Is.EqualTo(new[] { "down", "enter" }));
                SetTouch(
                    touchscreen.touches[0],
                    1,
                    TouchPhase.Moved,
                    PointerCenter + new Vector2(1f, 0f));
                Route(adapter, touchscreen.touches[0].position, LottiePointerPhase.Move);
                Assert.That(events, Is.EqualTo(new[] { "down", "enter", "move" }));
                SetTouch(
                    touchscreen.touches[0],
                    1,
                    TouchPhase.Ended,
                    PointerCenter + new Vector2(1f, 0f));
                Route(adapter, touchscreen.touches[0].press, LottiePointerPhase.Up);
                Assert.That(events, Is.EqualTo(new[]
                {
                    "down", "enter", "move", "up", "click", "exit"
                }));
                Assert.That(ActivePointerCount(adapter), Is.Zero);
                events.Clear();

                SetTouch(touchscreen.touches[0], 2, TouchPhase.Began, PointerCenter);
                Route(adapter, touchscreen.touches[0].press, LottiePointerPhase.Down);
                SetTouch(touchscreen.touches[0], 2, TouchPhase.Canceled, PointerCenter);
                Route(adapter, touchscreen.touches[0].press, LottiePointerPhase.Cancel);
                Assert.That(events, Is.EqualTo(new[] { "down", "enter", "exit" }));
                Assert.That(events, Does.Not.Contain("up"));
                Assert.That(events, Does.Not.Contain("click"));
                Assert.That(ActivePointerCount(adapter), Is.Zero);

                for (var touchId = 3; touchId < 35; touchId++)
                {
                    events.Clear();
                    Vector2 point = PointerCenter + new Vector2((touchId % 3) * 0.25f, 0f);
                    SetTouch(touchscreen.touches[0], touchId, TouchPhase.Began, point);
                    Route(adapter, touchscreen.touches[0].press, LottiePointerPhase.Down);
                    SetTouch(touchscreen.touches[0], touchId, TouchPhase.Ended, point);
                    Route(adapter, touchscreen.touches[0].press, LottiePointerPhase.Up);
                    Assert.That(Count(events, "click"), Is.EqualTo(1),
                        $"Touch {touchId} did not produce exactly one click.");
                    Assert.That(ActivePointerCount(adapter), Is.Zero);
                }

                Assert.That(ActivePointerCapacity(adapter), Is.LessThanOrEqualTo(4));
            }
            finally
            {
                if (adapter != null)
                    adapter.enabled = false;
                if (touchscreen != null && touchscreen.added)
                    UnityEngine.InputSystem.InputSystem.RemoveDevice(touchscreen);
                DestroyTestObjects(rendererObject, cameraObject, controller);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator MouseAndTouchRemainIndependentWhenLegacyIdsWouldCollide()
        {
            Mouse mouse = null;
            Touchscreen touchscreen = null;
            LottieAnimatorController controller = null;
            GameObject rendererObject = null;
            GameObject cameraObject = null;
            LottieInputSystemPointerAdapter adapter = null;
            var events = new List<string>();
            try
            {
                mouse = UnityEngine.InputSystem.InputSystem.AddDevice<Mouse>();
                touchscreen = UnityEngine.InputSystem.InputSystem.AddDevice<Touchscreen>();
                mouse.MakeCurrent();
                touchscreen.MakeCurrent();
                SetMouse(mouse, PointerCenter, false);

                controller = CreateController();
                adapter = CreateRunningAdapter(
                    controller,
                    out LottieRenderer renderer,
                    out rendererObject,
                    out cameraObject);
                renderer.StateMachineCustomEvent += events.Add;
                Assert.That(renderer.StartStateMachine(), Is.True);
                AssertPointerProjection(renderer, cameraObject);

                int collidingTouchId = unchecked(touchscreen.deviceId * 397 ^ mouse.deviceId);
                Assert.That(collidingTouchId, Is.Not.Zero);
                Assert.That(
                    unchecked(touchscreen.deviceId * 397 ^ collidingTouchId),
                    Is.EqualTo(mouse.deviceId),
                    "The fixture no longer exercises the legacy integer-id collision.");

                SetMouse(mouse, PointerCenter, true);
                Route(adapter, mouse.leftButton, LottiePointerPhase.Down);
                SetTouch(
                    touchscreen.touches[0],
                    collidingTouchId,
                    TouchPhase.Began,
                    PointerCenter + new Vector2(1f, 0f));
                Route(adapter, touchscreen.touches[0].press, LottiePointerPhase.Down);

                Assert.That(ActivePointerCount(adapter), Is.EqualTo(2));
                Assert.That(Count(events, "down"), Is.EqualTo(2));
                Assert.That(Count(events, "enter"), Is.EqualTo(2));

                SetTouch(
                    touchscreen.touches[0],
                    collidingTouchId,
                    TouchPhase.Ended,
                    PointerCenter + new Vector2(1f, 0f));
                Route(adapter, touchscreen.touches[0].press, LottiePointerPhase.Up);
                Assert.That(ActivePointerCount(adapter), Is.EqualTo(1));
                Assert.That(Count(events, "click"), Is.EqualTo(1));

                SetMouse(mouse, PointerCenter, false);
                Route(adapter, mouse.leftButton, LottiePointerPhase.Up);
                Assert.That(Count(events, "click"), Is.EqualTo(2));
                Assert.That(ActivePointerCount(adapter), Is.EqualTo(1));
            }
            finally
            {
                if (adapter != null)
                    adapter.enabled = false;
                if (mouse != null && mouse.added)
                    UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
                if (touchscreen != null && touchscreen.added)
                    UnityEngine.InputSystem.InputSystem.RemoveDevice(touchscreen);
                DestroyTestObjects(rendererObject, cameraObject, controller);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ReentrantDisableCancelsTheInFlightDownBeforeEnter()
        {
            Mouse mouse = null;
            LottieAnimatorController controller = null;
            GameObject rendererObject = null;
            GameObject cameraObject = null;
            LottieInputSystemPointerAdapter adapter = null;
            var events = new List<string>();
            try
            {
                mouse = UnityEngine.InputSystem.InputSystem.AddDevice<Mouse>();
                mouse.MakeCurrent();
                SetMouse(mouse, PointerCenter, false);

                controller = CreateController();
                adapter = CreateRunningAdapter(
                    controller,
                    out LottieRenderer renderer,
                    out rendererObject,
                    out cameraObject);
                bool disableOnDown = true;
                renderer.StateMachineCustomEvent += value =>
                {
                    events.Add(value);
                    if (disableOnDown && value == "down")
                    {
                        disableOnDown = false;
                        adapter.enabled = false;
                    }
                };
                Assert.That(renderer.StartStateMachine(), Is.True);
                AssertPointerProjection(renderer, cameraObject);

                SetMouse(mouse, PointerCenter, true);
                Route(adapter, mouse.leftButton, LottiePointerPhase.Down);
                Assert.That(adapter.enabled, Is.False);
                Assert.That(events, Is.EqualTo(new[] { "down" }));
                Assert.That(ActivePointerCount(adapter), Is.Zero);

                SetMouse(mouse, PointerCenter, false);
                Assert.That(events, Is.EqualTo(new[] { "down" }));

                events.Clear();
                adapter.enabled = true;
                DisableInputActions(adapter);
                SetMouse(mouse, PointerCenter + new Vector2(1f, 0f), false);
                Route(adapter, mouse.position, LottiePointerPhase.Move);

                Assert.That(events, Is.EqualTo(new[] { "move", "enter" }));
            }
            finally
            {
                if (adapter != null)
                    adapter.enabled = false;
                if (mouse != null && mouse.added)
                    UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
                DestroyTestObjects(rendererObject, cameraObject, controller);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ExitCallbackCanReenableWithoutDuplicatingInputActions()
        {
            Mouse mouse = null;
            LottieAnimatorController controller = null;
            GameObject rendererObject = null;
            GameObject cameraObject = null;
            LottieInputSystemPointerAdapter adapter = null;
            var events = new List<string>();
            try
            {
                mouse = UnityEngine.InputSystem.InputSystem.AddDevice<Mouse>();
                mouse.MakeCurrent();
                SetMouse(mouse, PointerCenter, false);
                controller = CreateController();
                adapter = CreateRunningAdapter(
                    controller,
                    out LottieRenderer renderer,
                    out rendererObject,
                    out cameraObject);
                bool reenableOnExit = true;
                renderer.StateMachineCustomEvent += value =>
                {
                    events.Add(value);
                    if (reenableOnExit && value == "exit")
                    {
                        reenableOnExit = false;
                        adapter.enabled = true;
                    }
                };
                Assert.That(renderer.StartStateMachine(), Is.True);
                AssertPointerProjection(renderer, cameraObject);

                SetMouse(mouse, PointerCenter + new Vector2(1f, 0f), false);
                Route(adapter, mouse.position, LottiePointerPhase.Move);
                Assert.That(events, Is.EqualTo(new[] { "move", "enter" }));
                events.Clear();

                adapter.enabled = false;
                Assert.That(adapter.enabled, Is.True);
                Assert.That(events, Is.EqualTo(new[] { "exit" }));
                Assert.That(ActivePointerCount(adapter), Is.Zero);

                events.Clear();
                DisableInputActions(adapter);
                SetMouse(mouse, PointerCenter + new Vector2(2f, 0f), false);
                Route(adapter, mouse.position, LottiePointerPhase.Move);
                SetMouse(mouse, PointerCenter + new Vector2(2f, 0f), true);
                Route(adapter, mouse.leftButton, LottiePointerPhase.Down);
                SetMouse(mouse, PointerCenter + new Vector2(2f, 0f), false);
                Route(adapter, mouse.leftButton, LottiePointerPhase.Up);
                Assert.That(events, Is.EqualTo(new[]
                {
                    "move", "enter", "down", "up", "click"
                }));
            }
            finally
            {
                if (adapter != null)
                    adapter.enabled = false;
                if (mouse != null && mouse.added)
                    UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
                DestroyTestObjects(rendererObject, cameraObject, controller);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator MissingCameraAfterDownCancelsCaptureAndReleasesTheSlot()
        {
            Mouse mouse = null;
            LottieAnimatorController controller = null;
            GameObject rendererObject = null;
            GameObject cameraObject = null;
            LottieInputSystemPointerAdapter adapter = null;
            var events = new List<string>();
            try
            {
                mouse = UnityEngine.InputSystem.InputSystem.AddDevice<Mouse>();
                mouse.MakeCurrent();
                SetMouse(mouse, PointerCenter, false);
                controller = CreateController();
                adapter = CreateRunningAdapter(
                    controller,
                    out LottieRenderer renderer,
                    out rendererObject,
                    out cameraObject);
                renderer.StateMachineCustomEvent += events.Add;
                Assert.That(renderer.StartStateMachine(), Is.True);
                AssertPointerProjection(renderer, cameraObject);

                SetMouse(mouse, PointerCenter, true);
                Route(adapter, mouse.leftButton, LottiePointerPhase.Down);
                Assert.That(events, Is.EqualTo(new[] { "down", "enter" }));
                events.Clear();

                Object.DestroyImmediate(cameraObject);
                cameraObject = null;
                Assert.That(Camera.main, Is.Null);
                SetMouse(mouse, PointerCenter + new Vector2(1f, 0f), true);
                Route(adapter, mouse.position, LottiePointerPhase.Move);

                Assert.That(events, Is.EqualTo(new[] { "exit" }));
                Assert.That(ActivePointerCount(adapter), Is.Zero);
                SetMouse(mouse, PointerCenter + new Vector2(2f, 0f), false);
                Route(adapter, mouse.leftButton, LottiePointerPhase.Up);
                Assert.That(events, Is.EqualTo(new[] { "exit" }));
            }
            finally
            {
                if (adapter != null)
                    adapter.enabled = false;
                if (mouse != null && mouse.added)
                    UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
                DestroyTestObjects(rendererObject, cameraObject, controller);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ActionCancellationDropsCaptureBeforeAStaleRelease()
        {
            Mouse mouse = null;
            LottieAnimatorController controller = null;
            GameObject rendererObject = null;
            GameObject cameraObject = null;
            LottieInputSystemPointerAdapter adapter = null;
            var events = new List<string>();
            try
            {
                mouse = UnityEngine.InputSystem.InputSystem.AddDevice<Mouse>();
                mouse.MakeCurrent();
                SetMouse(mouse, PointerCenter, false);
                controller = CreateController();
                adapter = CreateRunningAdapter(
                    controller,
                    out LottieRenderer renderer,
                    out rendererObject,
                    out cameraObject);
                renderer.StateMachineCustomEvent += events.Add;
                Assert.That(renderer.StartStateMachine(), Is.True);
                AssertPointerProjection(renderer, cameraObject);

                SetMouse(mouse, PointerCenter, true);
                Route(adapter, mouse.leftButton, LottiePointerPhase.Down);
                Assert.That(events, Is.EqualTo(new[] { "down", "enter" }));

                InvokeInternal(
                    adapter,
                    "OnInputCanceled",
                    default(InputAction.CallbackContext));
                Assert.That(events, Is.EqualTo(new[] { "down", "enter", "exit" }));
                Assert.That(ActivePointerCount(adapter), Is.Zero);

                SetMouse(mouse, PointerCenter, false);
                Route(adapter, mouse.leftButton, LottiePointerPhase.Up);
                Assert.That(events, Does.Not.Contain("up"));
                Assert.That(events, Does.Not.Contain("click"));
                Assert.That(ActivePointerCount(adapter), Is.Zero);
            }
            finally
            {
                if (adapter != null)
                    adapter.enabled = false;
                if (mouse != null && mouse.added)
                    UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
                DestroyTestObjects(rendererObject, cameraObject, controller);
            }
            yield return null;
        }

        private static LottieInputSystemPointerAdapter CreateRunningAdapter(
            LottieAnimatorController controller,
            out LottieRenderer renderer,
            out GameObject rendererObject,
            out GameObject cameraObject)
        {
            LottieAsset motion = controller.DefaultState.Motion;
            cameraObject = new GameObject("Lottie Input System test camera");
            var eventCamera = cameraObject.AddComponent<Camera>();
            eventCamera.enabled = false;
            eventCamera.orthographic = true;
            eventCamera.orthographicSize = motion.Height / 200f;
            eventCamera.nearClipPlane = 0.01f;
            eventCamera.farClipPlane = 10f;
            eventCamera.pixelRect = new Rect(0f, 0f, 100f, 100f);
            cameraObject.transform.position = new Vector3(0f, 0f, -2f);

            rendererObject = new GameObject("Lottie Input System pointer adapter test");
            rendererObject.SetActive(false);
            var collider = rendererObject.AddComponent<BoxCollider>();
            collider.size = new Vector3(
                motion.Width / 100f,
                motion.Height / 100f,
                0.1f);
            renderer = rendererObject.AddComponent<LottieRenderer>();
            renderer.PlayOnEnable = false;
            renderer.BackendPreference = LottieBackendPreference.Managed;
            renderer.Controller = controller;
            var adapter = rendererObject.AddComponent<LottieInputSystemPointerAdapter>();
            SetPrivateField(adapter, "eventCamera", eventCamera);
            SetPrivateField(adapter, "hitCollider", collider);
            rendererObject.SetActive(true);
            Physics.SyncTransforms();
            AssertInputActionsReady(adapter);
            DisableInputActions(adapter);
            Ray centerRay = eventCamera.ScreenPointToRay(PointerCenter);
            Assert.That(
                collider.Raycast(centerRay, out _, float.PositiveInfinity),
                Is.True);
            return adapter;
        }

        private static LottieAnimatorController CreateController()
        {
            if (!File.Exists(MotionPath))
            {
                File.WriteAllText(MotionPath, MotionJson, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(
                    MotionPath,
                    ImportAssetOptions.ForceSynchronousImport |
                    ImportAssetOptions.ForceUpdate);
            }
            LottieAsset motion = AssetDatabase.LoadAssetAtPath<LottieAsset>(MotionPath);
            Assert.That(motion, Is.Not.Null, $"Missing imported motion at {MotionPath}.");
            var state = CreateInternal<LottieAnimatorState>(
                "idle",
                "idle",
                motion,
                Vector2.zero);
            InvokeInternal(
                state,
                "SetDotLottieV2Data",
                LottieAnimatorStateKind.Playback,
                motion.AnimationId,
                motion,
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

            var interactions = new[]
            {
                Interaction(LottieAnimatorInteractionType.PointerMove, "move"),
                Interaction(LottieAnimatorInteractionType.PointerEnter, "enter"),
                Interaction(LottieAnimatorInteractionType.PointerExit, "exit"),
                Interaction(LottieAnimatorInteractionType.PointerDown, "down"),
                Interaction(LottieAnimatorInteractionType.PointerUp, "up"),
                Interaction(LottieAnimatorInteractionType.Click, "click")
            };
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            InvokeInternal(
                controller,
                "SetDotLottieV2ImportedData",
                "input-system-test",
                "Input System test",
                true,
                "s/input-system-test.json",
                "test-hash",
                new byte[] { 1 },
                string.Empty,
                new[] { state },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>(),
                interactions,
                "idle");
            Assert.That(controller.TryValidate(out string failure), Is.True, failure);
            return controller;
        }

        private static LottieAnimatorInteraction Interaction(
            LottieAnimatorInteractionType type,
            string customEvent)
        {
            var value = CreateInternal<LottieAnimatorOperand>(
                LottieAnimatorOperandKind.StringLiteral,
                0d,
                customEvent,
                false,
                string.Empty);
            var action = CreateInternal<LottieAnimatorAction>(
                LottieAnimatorActionType.FireCustomEvent,
                string.Empty,
                true,
                value,
                null,
                string.Empty);
            return CreateInternal<LottieAnimatorInteraction>(
                type,
                false,
                string.Empty,
                string.Empty,
                new[] { action });
        }

        private static void SetTouch(
            TouchControl touch,
            int touchId,
            TouchPhase phase,
            Vector2 position)
        {
            var state = new TouchState
            {
                touchId = touchId,
                phase = phase,
                position = position
            };
            InputState.Change(touch, state);
        }

        private static void SetMouse(Mouse mouse, Vector2 position, bool pressed)
        {
            var state = new MouseState { position = position };
            if (pressed)
                state = state.WithButton(MouseButton.Left);
            InputState.Change(mouse, state);
        }

        private static void Route(
            LottieInputSystemPointerAdapter adapter,
            InputControl control,
            LottiePointerPhase phase)
        {
            InvokeInternal(adapter, "Route", control, phase);
        }

        private static void AssertPointerProjection(
            LottieRenderer renderer,
            GameObject cameraObject)
        {
            var camera = cameraObject.GetComponent<Camera>();
            Assert.That(renderer.Asset, Is.Not.Null);
            Assert.That(
                renderer.TryProjectPointerRay(
                    camera.ScreenPointToRay(PointerCenter),
                    out _),
                Is.True);
        }

        private static void AssertInputActionsReady(
            LottieInputSystemPointerAdapter adapter)
        {
            var position = (InputAction)GetPrivateField(adapter, "positionAction");
            var press = (InputAction)GetPrivateField(adapter, "pressAction");
            Assert.That(position.enabled, Is.True);
            Assert.That(press.enabled, Is.True);
            Assert.That(position.controls.Count, Is.GreaterThan(0));
            Assert.That(press.controls.Count, Is.GreaterThan(0));
        }

        private static void DisableInputActions(LottieInputSystemPointerAdapter adapter)
        {
            ((InputAction)GetPrivateField(adapter, "positionAction")).Disable();
            ((InputAction)GetPrivateField(adapter, "pressAction")).Disable();
        }

        private static T CreateInternal<T>(params object[] arguments)
        {
            return (T)Activator.CreateInstance(
                typeof(T),
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                arguments,
                null);
        }

        private static void InvokeInternal(object instance, string methodName, params object[] arguments)
        {
            MethodInfo method = instance.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, $"Missing internal method {methodName}.");
            method.Invoke(instance, arguments);
        }

        private static void SetPrivateField(object instance, string fieldName, object value)
        {
            FieldInfo field = instance.GetType().GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Missing private field {fieldName}.");
            field.SetValue(instance, value);
        }

        private static object GetPrivateField(object instance, string fieldName)
        {
            FieldInfo field = instance.GetType().GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Missing private field {fieldName}.");
            return field.GetValue(instance);
        }

        private static int ActivePointerCapacity(LottieInputSystemPointerAdapter adapter)
        {
            return ActivePointers(adapter).Length;
        }

        private static int ActivePointerCount(LottieInputSystemPointerAdapter adapter)
        {
            Array pointers = ActivePointers(adapter);
            Type pointerType = pointers.GetType().GetElementType();
            FieldInfo active = pointerType.GetField(
                "Active",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(active, Is.Not.Null, "Active pointer state has no Active field.");
            var count = 0;
            for (var index = 0; index < pointers.Length; index++)
            {
                if ((bool)active.GetValue(pointers.GetValue(index)))
                    count++;
            }
            return count;
        }

        private static Array ActivePointers(LottieInputSystemPointerAdapter adapter)
        {
            FieldInfo field = typeof(LottieInputSystemPointerAdapter).GetField(
                "activePointers",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "Adapter has no active pointer storage.");
            return (Array)field.GetValue(adapter);
        }

        private static int Count(List<string> values, string expected)
        {
            var count = 0;
            for (var index = 0; index < values.Count; index++)
            {
                if (string.Equals(values[index], expected, StringComparison.Ordinal))
                    count++;
            }
            return count;
        }

        private static void DestroyTestObjects(
            GameObject rendererObject,
            GameObject cameraObject,
            LottieAnimatorController controller)
        {
            if (rendererObject != null)
                Object.Destroy(rendererObject);
            if (cameraObject != null)
                Object.Destroy(cameraObject);
            if (controller != null)
                Object.Destroy(controller);
        }
    }
}
#endif
