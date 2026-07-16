using System;
using UnityEngine;
using UnityEngine.Scripting;

namespace BabyCheese.Lottie.Tests
{
    /// <summary>
    /// Strongly references the public dotLottie state-machine surface from a player assembly.
    /// The high-stripping build smoke attaches this component to its disposable build scene.
    /// </summary>
    [Preserve]
    public sealed class LottieStateMachinePlayerSmoke : MonoBehaviour
    {
        [SerializeField] private LottieRenderer lottieRenderer;
        [SerializeField] private bool exerciseOnAwake;

        private int observedCallbacks;

        private void Awake()
        {
            if (exerciseOnAwake)
                ExercisePublicApi();
        }

        [Preserve]
        public void ExercisePublicApi()
        {
            if (lottieRenderer == null)
                return;

            lottieRenderer.StateMachineStarted += OnVoidEvent;
            lottieRenderer.StateMachineStopped += OnVoidEvent;
            lottieRenderer.StateMachineStateEntered += OnStringEvent;
            lottieRenderer.StateMachineStateExited += OnStringEvent;
            lottieRenderer.StateMachineTransitioned += OnTransition;
            lottieRenderer.StateMachineInputChanged += OnInput;
            lottieRenderer.StateMachineEventFired += OnStringEvent;
            lottieRenderer.StateMachineCustomEvent += OnStringEvent;
            lottieRenderer.OpenUrlRequested += OnUrl;
            lottieRenderer.OpenUrlBlocked += OnUrl;
            lottieRenderer.StateMachineError += OnStringEvent;

            _ = lottieRenderer.Controller;
            _ = lottieRenderer.CurrentState;
            _ = lottieRenderer.CurrentStateName;
            _ = lottieRenderer.CurrentStateId;
            _ = lottieRenderer.AnimatorParameters.Length;
            _ = lottieRenderer.IsStateMachineRunning;
            _ = lottieRenderer.StateMachineStatus;
            _ = lottieRenderer.ActiveStateMachineId;
            _ = lottieRenderer.SelectedEmbeddedStateMachineId;
            _ = lottieRenderer.OpenUrlRequiresUserInteraction;
            _ = lottieRenderer.OpenUrlAllowedPatternCount;
            _ = lottieRenderer.OpenUrlAllowedPatterns.Length;
            _ = lottieRenderer.HasStateBackgroundColor;
            _ = lottieRenderer.StateBackgroundColor;
            _ = lottieRenderer.BackgroundColor;
            _ = lottieRenderer.EffectiveBackgroundColor;
            _ = lottieRenderer.LastStateMachineError;

            lottieRenderer.SelectEmbeddedStateMachine(lottieRenderer.SelectedEmbeddedStateMachineId);
            lottieRenderer.LoadEmbeddedStateMachine(lottieRenderer.SelectedEmbeddedStateMachineId);
            lottieRenderer.SelectInitialEmbeddedStateMachine();
            lottieRenderer.LoadInitialEmbeddedStateMachine();
            lottieRenderer.StartStateMachine();
            lottieRenderer.OverrideState(lottieRenderer.CurrentStateName);
            lottieRenderer.OverrideCurrentState(lottieRenderer.CurrentStateName, true);
            lottieRenderer.SetNumericInput("numeric", 1d);
            lottieRenderer.TryGetNumericInput("numeric", out _);
            lottieRenderer.SetStringInput("string", "value");
            lottieRenderer.TryGetStringInput("string", out _);
            lottieRenderer.SetBooleanInput("boolean", true);
            lottieRenderer.TryGetBooleanInput("boolean", out _);
            lottieRenderer.FireEvent("event");
            lottieRenderer.PostStateMachineEvent(
                LottieAnimatorInteractionType.PointerMove,
                Vector2.zero);
            lottieRenderer.PostStateMachinePointer(
                0,
                LottiePointerPhase.Move,
                Vector2.zero,
                true);
            lottieRenderer.TryProjectPointerRay(new Ray(Vector3.back, Vector3.forward), out _);
            lottieRenderer.ConfigureOpenUrlPolicy(
                true,
                new[] { "https://example.com/*" },
                out _);
            lottieRenderer.StopStateMachine();
            lottieRenderer.ClearEmbeddedStateMachine();

            lottieRenderer.StateMachineStarted -= OnVoidEvent;
            lottieRenderer.StateMachineStopped -= OnVoidEvent;
            lottieRenderer.StateMachineStateEntered -= OnStringEvent;
            lottieRenderer.StateMachineStateExited -= OnStringEvent;
            lottieRenderer.StateMachineTransitioned -= OnTransition;
            lottieRenderer.StateMachineInputChanged -= OnInput;
            lottieRenderer.StateMachineEventFired -= OnStringEvent;
            lottieRenderer.StateMachineCustomEvent -= OnStringEvent;
            lottieRenderer.OpenUrlRequested -= OnUrl;
            lottieRenderer.OpenUrlBlocked -= OnUrl;
            lottieRenderer.StateMachineError -= OnStringEvent;
        }

        private void OnVoidEvent()
        {
            observedCallbacks++;
        }

        private void OnStringEvent(string value)
        {
            observedCallbacks += value?.Length ?? 0;
        }

        private void OnTransition(LottieStateMachineTransitionEvent value)
        {
            observedCallbacks += value.IsTweened ? 2 : 1;
        }

        private void OnInput(LottieStateMachineInputChange value)
        {
            observedCallbacks += value.Changed ? 2 : 1;
        }

        private void OnUrl(LottieOpenUrlRequest value)
        {
            observedCallbacks += value.IsAllowed ? 2 : 1;
        }
    }
}
