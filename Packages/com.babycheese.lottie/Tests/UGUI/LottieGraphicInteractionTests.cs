#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using BabyCheese.Lottie.UGUI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    internal sealed class LottieManualInputModule : BaseInputModule
    {
        public override void Process() { }
    }

    public sealed class LottieGraphicInteractionTests
    {
        private const string FixturePath =
            "Packages/com.babycheese.lottie/Tests/Fixtures/JugglingBall.json";
        private readonly List<Object> owned = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (var index = owned.Count - 1; index >= 0; index--)
            {
                if (owned[index] != null)
                    Object.DestroyImmediate(owned[index]);
            }
            owned.Clear();
        }

        [UnityTest]
        public IEnumerator MappingUsesEventCameraPivotCanvasScalerAndFittedContent()
        {
            LottieAsset asset = LoadFixture();
            Camera camera = CreateCamera();
            RenderMode[] modes =
            {
                RenderMode.ScreenSpaceOverlay,
                RenderMode.ScreenSpaceCamera,
                RenderMode.WorldSpace
            };

            for (var index = 0; index < modes.Length; index++)
            {
                Camera eventCamera = modes[index] == RenderMode.ScreenSpaceOverlay ? null : camera;
                Canvas canvas = CreateCanvas(modes[index], eventCamera, true);
                LottieGraphic graphic = CreateGraphic(canvas.transform, asset, null, $"Map {modes[index]}");
                graphic.rectTransform.pivot = new Vector2(0.2f, 0.8f);
                graphic.rectTransform.sizeDelta = new Vector2(1000f, 300f);
                Canvas.ForceUpdateCanvases();

                var expected = new Vector2(asset.Width * 0.25f, asset.Height * 0.75f);
                Vector2 screenPoint = CompositionToScreen(graphic, expected, eventCamera);
                Assert.That(
                    graphic.TryMapScreenPoint(
                        screenPoint,
                        eventCamera,
                        out Vector2 mapped,
                        out bool isOver),
                    Is.True);
                Assert.That(mapped.x, Is.EqualTo(expected.x).Within(0.02f));
                Assert.That(mapped.y, Is.EqualTo(expected.y).Within(0.02f));
                Assert.That(isOver, Is.True);

                Rect rect = graphic.rectTransform.rect;
                Vector2 letterboxScreen = RectTransformUtility.WorldToScreenPoint(
                    eventCamera,
                    graphic.rectTransform.TransformPoint(
                        new Vector2(rect.xMin + 1f, rect.center.y)));
                Assert.That(
                    graphic.TryMapScreenPoint(
                        letterboxScreen,
                        eventCamera,
                        out _,
                        out bool letterboxOver),
                    Is.True);
                Assert.That(letterboxOver, Is.False);

                graphic.PreserveAspect = false;
                screenPoint = CompositionToScreen(graphic, expected, eventCamera);
                Assert.That(
                    graphic.TryMapScreenPoint(screenPoint, eventCamera, out mapped, out isOver),
                    Is.True);
                Assert.That(mapped.x, Is.EqualTo(expected.x).Within(0.02f));
                Assert.That(mapped.y, Is.EqualTo(expected.y).Within(0.02f));
                Assert.That(isOver, Is.True);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator EventSystemPreservesCaptureMultiplePointersCancelTrustAndReentrancy()
        {
            LottieAsset asset = LoadFixture();
            var interactions = new[]
            {
                Interaction(LottieAnimatorInteractionType.PointerMove, "move"),
                Interaction(LottieAnimatorInteractionType.PointerEnter, "enter"),
                Interaction(LottieAnimatorInteractionType.PointerExit, "exit"),
                Interaction(LottieAnimatorInteractionType.PointerDown, "down"),
                Interaction(LottieAnimatorInteractionType.PointerUp, "up"),
                new LottieAnimatorInteraction(
                    LottieAnimatorInteractionType.Click,
                    false,
                    string.Empty,
                    string.Empty,
                    new[]
                    {
                        CustomEventAction("click"),
                        new LottieAnimatorAction(
                            LottieAnimatorActionType.OpenUrl,
                            string.Empty,
                            false,
                            null,
                            StringOperand("https://example.com/path"),
                            "_blank")
                    })
            };
            LottieAnimatorController controller = CreateController(asset, interactions);
            EventSystem eventSystem = CreateEventSystem();
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null, false);
            var raycaster = canvas.GetComponent<GraphicRaycaster>();
            LottieGraphic graphic = CreateGraphic(canvas.transform, null, controller, "Pointer routing");
            var events = new List<string>();
            var requested = new List<LottieOpenUrlRequest>();
            var blocked = new List<LottieOpenUrlRequest>();
            graphic.StateMachineCustomEvent += events.Add;
            graphic.OpenUrlRequested += requested.Add;
            graphic.OpenUrlBlocked += blocked.Add;
            Assert.That(
                graphic.ConfigureOpenUrlPolicy(
                    true,
                    new[] { "https://example.com/*" },
                    out string policyFailure),
                Is.True,
                policyFailure);

            yield return null;
            Assert.That(graphic.StartStateMachine(), Is.True, graphic.LastStateMachineError);
            Vector2 center = new Vector2(asset.Width * 0.5f, asset.Height * 0.5f);
            LogAssert.Expect(LogType.Error, new Regex("requires a trusted user interaction"));
            Assert.That(
                graphic.PostStateMachinePointer(90, LottiePointerPhase.Down, center, true),
                Is.True);
            Assert.That(
                graphic.PostStateMachinePointer(90, LottiePointerPhase.Up, center, true),
                Is.True);
            Assert.That(blocked, Has.Count.EqualTo(1));
            Assert.That(requested, Is.Empty);
            events.Clear();

            Vector2 inside = CompositionToScreen(graphic, center, null);
            Rect rect = graphic.rectTransform.rect;
            Vector2 outside = RectTransformUtility.WorldToScreenPoint(
                null,
                graphic.rectTransform.TransformPoint(
                    new Vector2(rect.xMax + 30f, rect.center.y)));
            PointerEventData first = Pointer(eventSystem, raycaster, graphic, 11, inside, true);
            PointerEventData second = Pointer(eventSystem, raycaster, graphic, 12, inside, true);

            graphic.OnPointerEnter(first);
            graphic.OnPointerDown(first);
            graphic.OnPointerDown(second);
            SetPointer(first, raycaster, null, outside, false);
            graphic.OnDrag(first);
            graphic.OnPointerUp(first);
            Assert.That(events.FindAll(value => value == "click"), Is.Empty);

            graphic.OnPointerUp(second);
            Assert.That(events.FindAll(value => value == "click"), Has.Count.EqualTo(1));
            Assert.That(requested, Has.Count.EqualTo(1));
            Assert.That(requested[0].HadTrustedUserInteraction, Is.True);

            PointerEventData canceled = Pointer(eventSystem, raycaster, graphic, 13, inside, true);
            graphic.OnPointerDown(canceled);
            graphic.OnCancel(canceled);
            graphic.OnPointerUp(canceled);
            Assert.That(events.FindAll(value => value == "click"), Has.Count.EqualTo(1));

            bool disableOnDown = true;
            graphic.StateMachineCustomEvent += value =>
            {
                if (disableOnDown && value == "down")
                    graphic.gameObject.SetActive(false);
            };
            PointerEventData reentrant = Pointer(eventSystem, raycaster, graphic, 14, inside, true);
            graphic.OnPointerDown(reentrant);
            Assert.That(graphic.gameObject.activeSelf, Is.False);
            Assert.That(graphic.IsStateMachineRunning, Is.False);
            disableOnDown = false;

            graphic.gameObject.SetActive(true);
            Assert.That(graphic.StartStateMachine(), Is.True, graphic.LastStateMachineError);
            graphic.StateMachineCustomEvent += value =>
            {
                if (value == "down" && graphic != null)
                    Object.DestroyImmediate(graphic.gameObject);
            };
            PointerEventData destroyed = Pointer(
                eventSystem,
                raycaster,
                graphic,
                15,
                inside,
                true);
            Assert.DoesNotThrow(() => graphic.OnPointerDown(destroyed));
            Assert.That(graphic == null, Is.True);
        }

        [UnityTest]
        public IEnumerator EventSystemCoordinatesDriveExactManagedLayerHits()
        {
            LottieAsset asset = LoadFixture();
            const string exactLayerName = "ball 3";
            var interaction = new LottieAnimatorInteraction(
                LottieAnimatorInteractionType.PointerDown,
                true,
                exactLayerName,
                string.Empty,
                new[] { CustomEventAction("layer-hit") });
            LottieAnimatorController controller = CreateController(asset, new[] { interaction });
            EventSystem eventSystem = CreateEventSystem();
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null, false);
            var raycaster = canvas.GetComponent<GraphicRaycaster>();
            LottieGraphic graphic = CreateGraphic(canvas.transform, null, controller, "Layer hit");
            var hitCount = 0;
            graphic.StateMachineCustomEvent += value =>
            {
                if (value == "layer-hit")
                    hitCount++;
            };

            yield return null;
            Assert.That(graphic.StartStateMachine(), Is.True, graphic.LastStateMachineError);
            Vector2 hitPoint = default;
            bool found = false;
            for (var y = 0; y <= 10 && !found; y++)
            {
                for (var x = 0; x <= 10 && !found; x++)
                {
                    var candidate = new Vector2(
                        asset.Width * x / 10f,
                        asset.Height * y / 10f);
                    int before = hitCount;
                    Assert.That(
                        graphic.PostStateMachinePointer(
                            500,
                            LottiePointerPhase.Down,
                            candidate,
                            true),
                        Is.True,
                        graphic.LastStateMachineError);
                    graphic.PostStateMachinePointer(
                        500,
                        LottiePointerPhase.Cancel,
                        candidate,
                        false);
                    if (hitCount > before)
                    {
                        hitPoint = candidate;
                        found = true;
                    }
                }
            }
            Assert.That(found, Is.True, $"No owned geometry hit was found for '{exactLayerName}'.");

            int scanHits = hitCount;
            Vector2 screenPoint = CompositionToScreen(graphic, hitPoint, null);
            PointerEventData pointer = Pointer(
                eventSystem,
                raycaster,
                graphic,
                501,
                screenPoint,
                true);
            graphic.OnPointerDown(pointer);
            Assert.That(hitCount, Is.EqualTo(scanHits + 1));
        }

        [UnityTest]
        public IEnumerator WarmedTwoThousandFortyEightEventPathAllocatesZeroBytes()
        {
            LottieAsset asset = LoadFixture();
            var interaction = new LottieAnimatorInteraction(
                LottieAnimatorInteractionType.PointerMove,
                false,
                string.Empty,
                string.Empty,
                Array.Empty<LottieAnimatorAction>());
            LottieAnimatorController controller = CreateController(asset, new[] { interaction });
            EventSystem eventSystem = CreateEventSystem();
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null, false);
            var raycaster = canvas.GetComponent<GraphicRaycaster>();
            LottieGraphic graphic = CreateGraphic(canvas.transform, null, controller, "Pointer GC");

            yield return null;
            Assert.That(graphic.StartStateMachine(), Is.True, graphic.LastStateMachineError);
            Vector2 first = CompositionToScreen(
                graphic,
                new Vector2(asset.Width * 0.4f, asset.Height * 0.5f),
                null);
            Vector2 second = CompositionToScreen(
                graphic,
                new Vector2(asset.Width * 0.6f, asset.Height * 0.5f),
                null);
            PointerEventData pointer = Pointer(eventSystem, raycaster, graphic, 30, first, true);
            for (var index = 0; index < 64; index++)
            {
                pointer.position = (index & 1) == 0 ? first : second;
                graphic.OnPointerMove(pointer);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (var index = 0; index < 2048; index++)
            {
                pointer.position = (index & 1) == 0 ? first : second;
                graphic.OnPointerMove(pointer);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            LottieGcAccounting.AssertZeroAllocations(
                allocated,
                "Warmed pointer-move routing allocated managed memory.");
            Debug.Log($"UGUI_TASK6_POINTER_GC events=2048;allocated_bytes={allocated}");
        }

        private LottieGraphic CreateGraphic(
            Transform parent,
            LottieAsset asset,
            LottieAnimatorController controller,
            string name)
        {
            var gameObject = Own(new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer)));
            gameObject.SetActive(false);
            gameObject.transform.SetParent(parent, false);
            var graphic = gameObject.AddComponent<LottieGraphic>();
            graphic.rectTransform.sizeDelta = new Vector2(600f, 300f);
            graphic.PlayOnEnable = false;
            graphic.BackendPreference = LottieBackendPreference.Managed;
            graphic.Asset = asset;
            graphic.Controller = controller;
            gameObject.SetActive(true);
            return graphic;
        }

        private Canvas CreateCanvas(RenderMode mode, Camera camera, bool withScaler)
        {
            var gameObject = Own(new GameObject(
                $"Canvas {mode}",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(GraphicRaycaster)));
            var canvas = gameObject.GetComponent<Canvas>();
            canvas.renderMode = mode;
            canvas.worldCamera = camera;
            if (mode == RenderMode.WorldSpace)
            {
                canvas.GetComponent<RectTransform>().sizeDelta = new Vector2(1280f, 720f);
                canvas.transform.position = Vector3.zero;
            }
            if (withScaler)
            {
                var scaler = gameObject.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1280f, 720f);
            }
            return canvas;
        }

        private EventSystem CreateEventSystem()
        {
            var gameObject = Own(new GameObject(
                "EventSystem",
                typeof(EventSystem),
                typeof(LottieManualInputModule)));
            return gameObject.GetComponent<EventSystem>();
        }

        private Camera CreateCamera()
        {
            var gameObject = Own(new GameObject("Event Camera", typeof(Camera)));
            var camera = gameObject.GetComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 360f;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            return camera;
        }

        private static PointerEventData Pointer(
            EventSystem eventSystem,
            BaseRaycaster raycaster,
            LottieGraphic graphic,
            int pointerId,
            Vector2 screenPoint,
            bool hitsGraphic)
        {
            var pointer = new PointerEventData(eventSystem) { pointerId = pointerId };
            SetPointer(
                pointer,
                raycaster,
                hitsGraphic ? graphic.gameObject : null,
                screenPoint,
                hitsGraphic);
            return pointer;
        }

        private static void SetPointer(
            PointerEventData pointer,
            BaseRaycaster raycaster,
            GameObject hit,
            Vector2 screenPoint,
            bool pressed)
        {
            var raycast = new RaycastResult
            {
                gameObject = hit,
                module = raycaster,
                screenPosition = screenPoint
            };
            pointer.position = screenPoint;
            pointer.pointerCurrentRaycast = raycast;
            if (pressed)
                pointer.pointerPressRaycast = raycast;
        }

        private static Vector2 CompositionToScreen(
            LottieGraphic graphic,
            Vector2 compositionPoint,
            Camera eventCamera)
        {
            LottieAsset asset = graphic.Asset ?? graphic.CurrentState?.Motion;
            Assert.That(asset, Is.Not.Null);
            Rect rect = graphic.rectTransform.rect;
            float scaleX = rect.width / asset.Width;
            float scaleY = rect.height / asset.Height;
            if (graphic.PreserveAspect)
            {
                float scale = Mathf.Min(scaleX, scaleY);
                scaleX = scale;
                scaleY = scale;
            }
            var localPoint = new Vector2(
                rect.center.x + (compositionPoint.x - asset.Width * 0.5f) * scaleX,
                rect.center.y + (asset.Height * 0.5f - compositionPoint.y) * scaleY);
            return RectTransformUtility.WorldToScreenPoint(
                eventCamera,
                graphic.rectTransform.TransformPoint(localPoint));
        }

        private LottieAnimatorController CreateController(
            LottieAsset motion,
            LottieAnimatorInteraction[] interactions)
        {
            var state = new LottieAnimatorState("idle", "idle", motion, Vector2.zero);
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
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            controller.name = "UGUI interaction controller";
            controller.SetDotLottieV2ImportedData(
                "ugui-interaction",
                "UGUI interaction",
                true,
                "s/ugui-interaction.json",
                "ugui-interaction-test",
                new byte[] { 1 },
                string.Empty,
                new[] { state },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>(),
                interactions,
                "idle");
            Assert.That(controller.TryValidate(out string failure), Is.True, failure);
            return Own(controller);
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
                new[] { CustomEventAction(customEvent) });
        }

        private static LottieAnimatorAction CustomEventAction(string value)
        {
            return new LottieAnimatorAction(
                LottieAnimatorActionType.FireCustomEvent,
                string.Empty,
                true,
                StringOperand(value),
                null,
                string.Empty);
        }

        private static LottieAnimatorOperand StringOperand(string value)
        {
            return new LottieAnimatorOperand(
                LottieAnimatorOperandKind.StringLiteral,
                0d,
                value,
                false,
                string.Empty);
        }

        private static LottieAsset LoadFixture()
        {
            AssetDatabase.ImportAsset(
                FixturePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(FixturePath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            return asset;
        }

        private T Own<T>(T value) where T : Object
        {
            owned.Add(value);
            return value;
        }
    }
}
#endif
