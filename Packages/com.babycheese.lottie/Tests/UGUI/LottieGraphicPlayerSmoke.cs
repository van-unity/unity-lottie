using BabyCheese.Lottie.UGUI;
using UnityEngine;
using UnityEngine.Scripting;

namespace BabyCheese.Lottie.Tests
{
    /// <summary>Roots and invokes the public UGUI surface in high-stripping player smokes.</summary>
    [Preserve]
    public sealed class LottieGraphicPlayerSmoke : MonoBehaviour
    {
        [SerializeField] private LottieGraphic lottieGraphic;
        [SerializeField] private bool exerciseOnAwake = true;

        private void Awake()
        {
            if (exerciseOnAwake)
                ExercisePublicApi();
        }

        [Preserve]
        public void ExercisePublicApi()
        {
            if (lottieGraphic == null)
                return;

            _ = lottieGraphic.Asset;
            _ = lottieGraphic.Controller;
            _ = lottieGraphic.ActiveRenderPath;
            _ = lottieGraphic.OutputTexture;
            _ = lottieGraphic.VertexCount;
            _ = lottieGraphic.PreserveAspect;
            _ = lottieGraphic.TimeSeconds;
            _ = lottieGraphic.NormalizedTime;
            _ = lottieGraphic.IsPlaying;
            _ = lottieGraphic.IsStateMachineRunning;
            _ = lottieGraphic.EffectiveBackgroundColor;
            _ = lottieGraphic.AvailableThemes.Length;
            _ = lottieGraphic.AvailableBindings.Length;

            lottieGraphic.SetNativeSize();
            lottieGraphic.PreserveAspect = !lottieGraphic.PreserveAspect;
            lottieGraphic.PreserveAspect = !lottieGraphic.PreserveAspect;
            lottieGraphic.Play();
            lottieGraphic.Advance(0f);
            lottieGraphic.Pause();
            lottieGraphic.SeekNormalized(0f);
            lottieGraphic.ConfigureOpenUrlPolicy(
                true,
                new[] { "https://example.com/*" },
                out _);
            lottieGraphic.PostStateMachinePointer(
                0,
                LottiePointerPhase.Move,
                Vector2.zero,
                true);
            lottieGraphic.ClearTheme();
            lottieGraphic.ResetBindings();
            lottieGraphic.Stop();
            Debug.Log("LottieGraphicPlayerSmoke.ExercisePublicApi completed.");
        }
    }
}
