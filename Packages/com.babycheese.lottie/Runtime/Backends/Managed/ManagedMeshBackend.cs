using UnityEngine;
using UnityEngine.Rendering;

namespace BabyCheese.Lottie
{
    internal sealed class ManagedMeshBackend : ILottieRenderBackend
    {
        private MeshFilter meshFilter;
        private LottieAsset asset;
        private int displayedFrame = -1;

        public bool Supports(LottieAsset candidate, RenderPath path)
        {
            return candidate != null && candidate.IsValid && candidate.BakedFrameCount > 0;
        }

        public void Prepare(LottieRenderer renderer, LottieAsset candidate)
        {
            asset = candidate;
            meshFilter = renderer.MeshFilter;
            displayedFrame = -1;
            Evaluate(0f);
        }

        public void Evaluate(float timeSeconds)
        {
            if (asset == null || meshFilter == null || asset.BakedFrameCount == 0)
                return;

            var frame = Mathf.FloorToInt(timeSeconds * asset.FrameRate + 0.0001f);
            frame %= asset.BakedFrameCount;
            if (frame < 0)
                frame += asset.BakedFrameCount;
            if (frame == displayedFrame)
                return;

            meshFilter.sharedMesh = asset.GetBakedFrame(frame);
            displayedFrame = frame;
        }

        public void Render(CommandBuffer commandBuffer)
        {
            // MeshRenderer submits the imported shared mesh through URP.
        }

        public void Dispose()
        {
            if (meshFilter != null)
                meshFilter.sharedMesh = null;
            meshFilter = null;
            asset = null;
            displayedFrame = -1;
        }
    }
}

