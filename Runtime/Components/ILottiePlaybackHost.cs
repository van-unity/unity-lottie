using UnityEngine;

namespace BabyCheese.Lottie
{
    internal interface ILottiePlaybackHost
    {
        LottieAsset SerializedAsset { get; set; }
        LottieAnimatorController SerializedController { get; set; }
        bool SerializedPlayOnEnable { get; set; }
        LottieLoopMode SerializedLoopMode { get; set; }
        LottieBackendPreference SerializedBackendPreference { get; set; }
        float SerializedSpeed { get; set; }
        Material SerializedMaterialOverride { get; set; }
        LottieLightingMode SerializedLightingMode { get; set; }
        Color SerializedBackgroundColor { get; set; }
        string SerializedEmbeddedStateMachineId { get; set; }
        LottieOpenUrlPolicy SerializedOpenUrlPolicy { get; set; }
        bool IsActiveAndEnabled { get; }
        Object Context { get; }
        ILottieRenderSurface RenderSurface { get; }
        void ForgetPreparedMaterial();
    }
}
