using UnityEngine;

namespace BabyCheese.Lottie
{
    internal interface ILottieRenderSurface
    {
        bool RequiresSharedFrameMesh { get; }
        bool Prepare(LottieAsset asset);
        void PrepareManaged(
            LottieGeometryArena geometryArena,
            Mesh sharedFrameMesh,
            string gradientName);
        void SetManagedLayer(
            int index,
            Vector4 transformRow0,
            Vector4 transformRow1,
            Vector4 style);
        void PresentManaged(Mesh mesh, int frameIndex, bool useFrameSelection);
        void PrepareNative(LottieAsset asset, Texture texture);
        void PresentBackground(LottieAsset asset, Color color);
        void ClearOutput();
    }
}
