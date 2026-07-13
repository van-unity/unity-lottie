using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace BabyCheese.Lottie
{
    /// <summary>
    /// Composes one world transform per layer from immutable SoA channels. Each worker
    /// walks its own parent chain, so it never depends on another worker's output order.
    /// </summary>
    [BurstCompile]
    internal struct LottieComposeTransformsJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<float2> Anchors;
        [ReadOnly] public NativeArray<float2> Positions;
        [ReadOnly] public NativeArray<float> Rotations;
        [ReadOnly] public NativeArray<float2> Scales;
        [ReadOnly] public NativeArray<float> Skews;
        [ReadOnly] public NativeArray<float> SkewAxes;
        [ReadOnly] public NativeArray<int> ParentIndices;
        [WriteOnly] public NativeArray<float3x3> WorldTransforms;

        public void Execute(int index)
        {
            float3x3 world = ComposeLocal(index);
            int parent = ParentIndices[index];

            // Import validation owns cycle and bounds rejection. The depth bound keeps
            // corrupted input from turning a Burst worker into an infinite loop.
            for (int depth = 0; parent >= 0 && depth < ParentIndices.Length; depth++)
            {
                world = math.mul(ComposeLocal(parent), world);
                parent = ParentIndices[parent];
            }

            WorldTransforms[index] = world;
        }

        internal void ExecuteSingleThreaded()
        {
            for (int index = 0; index < ParentIndices.Length; index++)
                Execute(index);
        }

        private float3x3 ComposeLocal(int index)
        {
            return LottieMath.Compose2D(
                Anchors[index],
                Positions[index],
                Rotations[index],
                Scales[index],
                Skews[index],
                SkewAxes[index]);
        }
    }
}
