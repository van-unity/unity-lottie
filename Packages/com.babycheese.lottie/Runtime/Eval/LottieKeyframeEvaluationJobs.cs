using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace BabyCheese.Lottie
{
    [BurstCompile]
    internal static class LottiePropertyEvaluation
    {
        internal static float4 EvaluateProperty(
            NativeArray<byte> bytes,
            in LottiePropertyIrHeader header,
            int propertyIndex,
            float frame)
        {
            LottiePropertyIrPropertyRecord property = LottiePropertyIr.ReadPropertyUnchecked(
                bytes,
                header,
                propertyIndex);
            if (property.IsStatic || property.KeyframeCount <= 0)
                return property.ValueOrigin;

            uint cumulativeTimeDelta = 0;
            var cumulativeValueDelta = int4.zero;
            var startKeyframe = default(LottiePropertyIrKeyframeRecord);
            var startTime = 0f;
            var startValue = float4.zero;
            for (var localKeyframe = 0;
                 localKeyframe < property.KeyframeCount;
                 localKeyframe++)
            {
                LottiePropertyIrKeyframeRecord currentKeyframe =
                    LottiePropertyIr.ReadKeyframeUnchecked(
                        bytes,
                        header,
                        property.FirstKeyframe + localKeyframe);
                cumulativeTimeDelta += currentKeyframe.TimeDelta;
                cumulativeValueDelta += currentKeyframe.ValueDelta;
                float currentTime = LottiePropertyIr.DecodeTime(
                    property,
                    cumulativeTimeDelta);
                float4 currentValue = LottiePropertyIr.DecodeValue(
                    property,
                    cumulativeValueDelta);

                if (localKeyframe == 0)
                {
                    if (frame <= currentTime)
                        return currentValue;
                }
                else if (frame < currentTime)
                {
                    return Interpolate(
                        property.ValueType,
                        startKeyframe,
                        startTime,
                        startValue,
                        currentTime,
                        currentValue,
                        frame);
                }
                else if (frame == currentTime)
                {
                    return currentValue;
                }

                startKeyframe = currentKeyframe;
                startTime = currentTime;
                startValue = currentValue;
            }

            return startValue;
        }

        private static float4 Interpolate(
            LottiePropertyValueType valueType,
            in LottiePropertyIrKeyframeRecord startKeyframe,
            float startTime,
            float4 startValue,
            float endTime,
            float4 endValue,
            float frame)
        {
            if (startKeyframe.Hold != 0)
                return startValue;

            float duration = endTime - startTime;
            if (duration <= 0f)
                return endValue;
            float progress = math.saturate((frame - startTime) / duration);
            float easedX = Ease(startKeyframe, 0, progress);
            if (valueType == LottiePropertyValueType.Float2 &&
                (startKeyframe.HasSpatialOut || startKeyframe.HasSpatialIn))
            {
                float2 start = startValue.xy;
                float2 end = endValue.xy;
                float2 controlOut = start +
                                    (startKeyframe.HasSpatialOut
                                        ? startKeyframe.SpatialOut.xy
                                        : float2.zero);
                float2 controlIn = end +
                                   (startKeyframe.HasSpatialIn
                                       ? startKeyframe.SpatialIn.xy
                                       : float2.zero);
                float2 spatial = LottieMath.SpatialBezier(
                    start,
                    controlOut,
                    controlIn,
                    end,
                    easedX);
                return new float4(spatial, 0f, 0f);
            }
            if (valueType == LottiePropertyValueType.Float3 &&
                (startKeyframe.HasSpatialOut || startKeyframe.HasSpatialIn))
            {
                float3 start = startValue.xyz;
                float3 end = endValue.xyz;
                float3 controlOut = start +
                                    (startKeyframe.HasSpatialOut
                                        ? startKeyframe.SpatialOut.xyz
                                        : float3.zero);
                float3 controlIn = end +
                                   (startKeyframe.HasSpatialIn
                                       ? startKeyframe.SpatialIn.xyz
                                       : float3.zero);
                float inverse = 1f - easedX;
                float3 spatial = inverse * inverse * inverse * start +
                                 3f * inverse * inverse * easedX * controlOut +
                                 3f * inverse * easedX * easedX * controlIn +
                                 easedX * easedX * easedX * end;
                return new float4(spatial, 0f);
            }

            return new float4(
                math.lerp(startValue.x, endValue.x, easedX),
                math.lerp(startValue.y, endValue.y, Ease(startKeyframe, 1, progress)),
                math.lerp(startValue.z, endValue.z, Ease(startKeyframe, 2, progress)),
                math.lerp(startValue.w, endValue.w, Ease(startKeyframe, 3, progress)));
        }

        private static float Ease(
            in LottiePropertyIrKeyframeRecord keyframe,
            int component,
            float progress)
        {
            return LottieMath.CubicBezierEasing(
                progress,
                keyframe.OutHandleX[component],
                keyframe.OutHandleY[component],
                keyframe.InHandleX[component],
                keyframe.InHandleY[component]);
        }
    }

    [BurstCompile]
    internal struct LottieEvaluatePropertiesJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<byte> Bytes;
        public LottiePropertyIrHeader Header;
        [WriteOnly] public NativeArray<float4> Output;
        public float Frame;

        public void Execute(int index)
        {
            Output[index] = LottiePropertyEvaluation.EvaluateProperty(
                Bytes,
                Header,
                index,
                Frame);
        }

        internal void ExecuteSingleThreaded()
        {
            for (var index = 0; index < Header.PropertyCount; index++)
                Execute(index);
        }
    }
}
