using System;
using UnityEngine.Rendering;

namespace BabyCheese.Lottie
{
    public interface ILottieRenderBackend : IDisposable
    {
        bool Supports(LottieAsset asset, RenderPath path);
        void Prepare(LottieRenderer renderer, LottieAsset asset);
        void Evaluate(float timeSeconds);
        void Render(CommandBuffer commandBuffer);
    }
}

