using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace BabyCheese.Lottie
{
    /// <summary>
    /// Routes real Input System mouse, pen, and touch gestures through a world-space Collider to
    /// a LottieRenderer. This optional assembly is excluded when the Input System is absent.
    /// </summary>
    [AddComponentMenu("BabyCheese/Lottie Input System Pointer Adapter")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(LottieRenderer))]
    public sealed class LottieInputSystemPointerAdapter : MonoBehaviour
    {
        [SerializeField] private Camera eventCamera;
        [SerializeField] private Collider hitCollider;

        private LottieRenderer lottieRenderer;
        private InputAction positionAction;
        private InputAction pressAction;
        private ActivePointer[] activePointers = Array.Empty<ActivePointer>();
        private int nextPointerId = int.MinValue;

        private struct ActivePointer
        {
            internal int Id;
            internal int DeviceId;
            internal TouchControl Touch;
            internal bool Active;
            internal bool Pressed;
            internal bool IsTouch;
            internal Vector2 LastCompositionPoint;
        }

        private void Awake()
        {
            CacheComponents();
        }

        private void OnEnable()
        {
            CacheComponents();
            positionAction = new InputAction(
                "Lottie Pointer Position",
                InputActionType.PassThrough);
            positionAction.AddBinding("<Mouse>/position");
            positionAction.AddBinding("<Pen>/position");
            positionAction.AddBinding("<Touchscreen>/touch*/position");
            positionAction.performed += OnPosition;
            positionAction.canceled += OnInputCanceled;

            pressAction = new InputAction(
                "Lottie Pointer Press",
                InputActionType.PassThrough);
            pressAction.AddBinding("<Mouse>/leftButton");
            pressAction.AddBinding("<Pen>/tip");
            pressAction.AddBinding("<Touchscreen>/touch*/press");
            pressAction.performed += OnPressChanged;
            pressAction.canceled += OnInputCanceled;
            positionAction.Enable();
            pressAction.Enable();
        }

        private void OnDisable()
        {
            InputAction oldPositionAction = positionAction;
            InputAction oldPressAction = pressAction;
            positionAction = null;
            pressAction = null;
            if (oldPositionAction != null)
            {
                oldPositionAction.performed -= OnPosition;
                oldPositionAction.canceled -= OnInputCanceled;
                oldPositionAction.Disable();
                oldPositionAction.Dispose();
            }
            if (oldPressAction != null)
            {
                oldPressAction.performed -= OnPressChanged;
                oldPressAction.canceled -= OnInputCanceled;
                oldPressAction.Disable();
                oldPressAction.Dispose();
            }
            CancelActivePointers();
        }

        private void OnPosition(InputAction.CallbackContext context)
        {
            TouchControl touch = FindTouch(context.control);
            if (touch != null)
            {
                UnityEngine.InputSystem.TouchPhase phase = touch.phase.ReadValue();
                if (phase != UnityEngine.InputSystem.TouchPhase.Moved &&
                    phase != UnityEngine.InputSystem.TouchPhase.Stationary)
                {
                    return;
                }
                int activeIndex = FindActivePointer(context.control.device.deviceId, touch);
                if (activeIndex < 0 || !activePointers[activeIndex].Pressed)
                    return;
            }
            Route(context.control, LottiePointerPhase.Move);
        }

        private void OnPress(InputAction.CallbackContext context)
        {
            TouchControl touch = FindTouch(context.control);
            int activeIndex = FindActivePointer(context.control.device.deviceId, touch);
            if (activeIndex >= 0 && activePointers[activeIndex].Pressed)
                return;
            Route(context.control, LottiePointerPhase.Down);
        }

        private void OnPressChanged(InputAction.CallbackContext context)
        {
            if (context.ReadValue<float>() >= 0.5f)
                OnPress(context);
            else if (IsCanceledTouch(context.control))
                Route(context.control, LottiePointerPhase.Cancel);
            else
                OnRelease(context);
        }

        private void OnInputCanceled(InputAction.CallbackContext context)
        {
            CancelActivePointers();
        }

        private void OnRelease(InputAction.CallbackContext context)
        {
            Route(context.control, LottiePointerPhase.Up);
        }

        private void Route(
            InputControl control,
            LottiePointerPhase phase)
        {
            if (lottieRenderer == null || control == null)
                return;

            TouchControl touch = FindTouch(control);
            int deviceId = control.device.deviceId;
            int activeIndex = FindActivePointer(deviceId, touch);
            if (!TryGetScreenPosition(control, out Vector2 screenPosition))
            {
                if (activeIndex >= 0)
                    CancelPointer(activeIndex);
                return;
            }

            Camera camera = eventCamera != null ? eventCamera : Camera.main;
            if (camera == null)
            {
                if (activeIndex >= 0)
                    CancelPointer(activeIndex);
                return;
            }
            Ray ray = camera.ScreenPointToRay(screenPosition);
            if (!lottieRenderer.TryProjectPointerRay(ray, out Vector2 compositionPoint))
            {
                if (activeIndex >= 0)
                    CancelPointer(activeIndex);
                return;
            }

            bool isOverRenderer = hitCollider != null &&
                                  hitCollider.enabled &&
                                  hitCollider.gameObject.activeInHierarchy &&
                                  hitCollider.Raycast(ray, out _, float.PositiveInfinity);
            if (phase == LottiePointerPhase.Cancel)
            {
                if (activeIndex >= 0)
                {
                    activePointers[activeIndex].LastCompositionPoint = compositionPoint;
                    CancelPointer(activeIndex);
                }
                return;
            }
            if (phase == LottiePointerPhase.Up &&
                (activeIndex < 0 || !activePointers[activeIndex].Pressed))
            {
                return;
            }

            activeIndex = GetOrCreateActivePointer(deviceId, touch);
            int pointerId = activePointers[activeIndex].Id;
            activePointers[activeIndex].LastCompositionPoint = compositionPoint;
            if (phase == LottiePointerPhase.Down)
                activePointers[activeIndex].Pressed = true;

            bool routed = lottieRenderer.PostTrustedStateMachinePointer(
                pointerId,
                phase,
                compositionPoint,
                isOverRenderer);
            if (!routed || this == null || !isActiveAndEnabled)
            {
                activeIndex = FindActivePointerById(pointerId);
                if (activeIndex >= 0)
                {
                    activePointers[activeIndex].Pressed = false;
                    activePointers[activeIndex].Active = false;
                    activePointers[activeIndex].DeviceId = 0;
                    activePointers[activeIndex].Touch = null;
                }
                return;
            }

            activeIndex = FindActivePointerById(pointerId);
            if (activeIndex < 0)
                return;
            activePointers[activeIndex].LastCompositionPoint = compositionPoint;
            if (phase == LottiePointerPhase.Up)
            {
                activePointers[activeIndex].Pressed = false;
                if (activePointers[activeIndex].IsTouch)
                    CancelPointer(activeIndex);
            }
        }

        private void CancelActivePointers()
        {
            for (var index = 0; index < activePointers.Length; index++)
            {
                if (!activePointers[index].Active)
                    continue;
                CancelPointer(index);
            }
        }

        private void CancelPointer(int activeIndex)
        {
            int pointerId = activePointers[activeIndex].Id;
            Vector2 point = activePointers[activeIndex].LastCompositionPoint;
            activePointers[activeIndex].Pressed = false;
            activePointers[activeIndex].Active = false;
            activePointers[activeIndex].DeviceId = 0;
            activePointers[activeIndex].Touch = null;
            if (lottieRenderer != null)
            {
                lottieRenderer.PostTrustedStateMachinePointer(
                    pointerId,
                    LottiePointerPhase.Cancel,
                    point,
                    false);
            }
        }

        private void CacheComponents()
        {
            if (lottieRenderer == null)
                lottieRenderer = GetComponent<LottieRenderer>();
            if (hitCollider == null)
                hitCollider = GetComponent<Collider>();
        }

        private int FindActivePointer(int deviceId, TouchControl touch)
        {
            for (var index = 0; index < activePointers.Length; index++)
            {
                if (activePointers[index].Active &&
                    activePointers[index].DeviceId == deviceId &&
                    ReferenceEquals(activePointers[index].Touch, touch))
                {
                    return index;
                }
            }
            return -1;
        }

        private int FindActivePointerById(int pointerId)
        {
            for (var index = 0; index < activePointers.Length; index++)
            {
                if (activePointers[index].Active && activePointers[index].Id == pointerId)
                    return index;
            }
            return -1;
        }

        private int GetOrCreateActivePointer(int deviceId, TouchControl touch)
        {
            int existing = FindActivePointer(deviceId, touch);
            if (existing >= 0)
            {
                activePointers[existing].IsTouch = touch != null;
                return existing;
            }
            for (var index = 0; index < activePointers.Length; index++)
            {
                if (activePointers[index].Active)
                    continue;
                activePointers[index].Id = AllocatePointerId();
                activePointers[index].DeviceId = deviceId;
                activePointers[index].Touch = touch;
                activePointers[index].Active = true;
                activePointers[index].Pressed = false;
                activePointers[index].IsTouch = touch != null;
                return index;
            }
            int newIndex = activePointers.Length;
            Array.Resize(ref activePointers, Math.Max(4, newIndex * 2));
            activePointers[newIndex].Id = AllocatePointerId();
            activePointers[newIndex].DeviceId = deviceId;
            activePointers[newIndex].Touch = touch;
            activePointers[newIndex].Active = true;
            activePointers[newIndex].IsTouch = touch != null;
            return newIndex;
        }

        private int AllocatePointerId()
        {
            int pointerId;
            do
            {
                pointerId = nextPointerId;
                nextPointerId = unchecked(nextPointerId + 1);
            }
            while (FindActivePointerById(pointerId) >= 0);
            return pointerId;
        }

        private static bool IsCanceledTouch(InputControl control)
        {
            TouchControl touch = FindTouch(control);
            return touch != null &&
                   touch.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Canceled;
        }

        private static bool TryGetScreenPosition(
            InputControl control,
            out Vector2 screenPosition)
        {
            TouchControl touch = FindTouch(control);
            if (touch != null)
            {
                screenPosition = touch.position.ReadValue();
                return true;
            }
            if (control.device is UnityEngine.InputSystem.Pointer pointer)
            {
                screenPosition = pointer.position.ReadValue();
                return true;
            }
            screenPosition = default;
            return false;
        }

        private static TouchControl FindTouch(InputControl control)
        {
            InputControl current = control;
            while (current != null && !(current is TouchControl))
                current = current.parent;
            return current as TouchControl;
        }
    }
}
