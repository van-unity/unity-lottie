using System;
using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace BabyCheese.Lottie
{
    [Flags]
    internal enum LottieKeyframeStreamFlags : byte
    {
        None = 0,
        SpatialTangents = 1 << 0
    }

    /// <summary>Identifies one property's contiguous range in the shared keyframe arrays.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct LottieKeyframeStream
    {
        internal readonly int FirstKeyframe;
        internal readonly int KeyframeCount;
        internal readonly LottieKeyframeStreamFlags Flags;

        internal bool UsesSpatialTangents =>
            (Flags & LottieKeyframeStreamFlags.SpatialTangents) != 0;

        internal LottieKeyframeStream(
            int firstKeyframe,
            int keyframeCount,
            LottieKeyframeStreamFlags flags = LottieKeyframeStreamFlags.None)
        {
            FirstKeyframe = firstKeyframe;
            KeyframeCount = keyframeCount;
            Flags = flags;
        }
    }

    [BurstCompile]
    internal static class LottieKeyframeEvaluation
    {
        internal static float EvaluateScalar(
            in LottieKeyframeStream stream,
            float frame,
            NativeArray<float> times,
            NativeArray<byte> holdFlags,
            NativeArray<float4> outHandleX,
            NativeArray<float4> outHandleY,
            NativeArray<float4> inHandleX,
            NativeArray<float4> inHandleY,
            NativeArray<float> values)
        {
            if (stream.KeyframeCount <= 0)
                return 0f;

            if (!TryFindSegment(stream, frame, times, out int start, out int end, out float progress))
                return values[start];

            return LottieMath.Interpolate(
                values[start],
                values[end],
                progress,
                holdFlags[start] != 0,
                outHandleX[start].x,
                outHandleY[start].x,
                inHandleX[start].x,
                inHandleY[start].x);
        }

        internal static float2 EvaluateFloat2(
            in LottieKeyframeStream stream,
            float frame,
            NativeArray<float> times,
            NativeArray<byte> holdFlags,
            NativeArray<float4> outHandleX,
            NativeArray<float4> outHandleY,
            NativeArray<float4> inHandleX,
            NativeArray<float4> inHandleY,
            NativeArray<float2> spatialOutTangents,
            NativeArray<float2> spatialInTangents,
            NativeArray<float2> values)
        {
            if (stream.KeyframeCount <= 0)
                return float2.zero;

            if (!TryFindSegment(stream, frame, times, out int start, out int end, out float progress))
                return values[start];
            if (holdFlags[start] != 0)
                return values[start];

            float easedX = Ease(
                start,
                0,
                progress,
                outHandleX,
                outHandleY,
                inHandleX,
                inHandleY);
            if (stream.UsesSpatialTangents)
            {
                float2 startValue = values[start];
                float2 endValue = values[end];
                return LottieMath.SpatialBezier(
                    startValue,
                    startValue + spatialOutTangents[start],
                    endValue + spatialInTangents[start],
                    endValue,
                    easedX);
            }

            float easedY = Ease(
                start,
                1,
                progress,
                outHandleX,
                outHandleY,
                inHandleX,
                inHandleY);
            return new float2(
                math.lerp(values[start].x, values[end].x, easedX),
                math.lerp(values[start].y, values[end].y, easedY));
        }

        internal static float4 EvaluateFloat4(
            in LottieKeyframeStream stream,
            float frame,
            NativeArray<float> times,
            NativeArray<byte> holdFlags,
            NativeArray<float4> outHandleX,
            NativeArray<float4> outHandleY,
            NativeArray<float4> inHandleX,
            NativeArray<float4> inHandleY,
            NativeArray<float4> values)
        {
            if (stream.KeyframeCount <= 0)
                return float4.zero;

            if (!TryFindSegment(stream, frame, times, out int start, out int end, out float progress))
                return values[start];
            if (holdFlags[start] != 0)
                return values[start];

            float4 startValue = values[start];
            float4 endValue = values[end];
            return new float4(
                math.lerp(startValue.x, endValue.x, Ease(
                    start, 0, progress, outHandleX, outHandleY, inHandleX, inHandleY)),
                math.lerp(startValue.y, endValue.y, Ease(
                    start, 1, progress, outHandleX, outHandleY, inHandleX, inHandleY)),
                math.lerp(startValue.z, endValue.z, Ease(
                    start, 2, progress, outHandleX, outHandleY, inHandleX, inHandleY)),
                math.lerp(startValue.w, endValue.w, Ease(
                    start, 3, progress, outHandleX, outHandleY, inHandleX, inHandleY)));
        }

        private static bool TryFindSegment(
            in LottieKeyframeStream stream,
            float frame,
            NativeArray<float> times,
            out int start,
            out int end,
            out float progress)
        {
            int first = stream.FirstKeyframe;
            int last = first + stream.KeyframeCount - 1;
            start = first;
            end = first;
            progress = 0f;

            if (stream.KeyframeCount == 1 || frame <= times[first])
                return false;
            if (frame >= times[last])
            {
                start = last;
                end = last;
                return false;
            }

            int lower = first;
            int upper = last;
            while (upper - lower > 1)
            {
                int middle = lower + (upper - lower) / 2;
                if (times[middle] <= frame)
                    lower = middle;
                else
                    upper = middle;
            }

            start = lower;
            end = upper;
            float duration = times[end] - times[start];
            if (duration <= 0f)
            {
                start = end;
                progress = 1f;
                return false;
            }

            progress = math.saturate((frame - times[start]) / duration);
            return true;
        }

        private static float Ease(
            int keyframe,
            int component,
            float progress,
            NativeArray<float4> outHandleX,
            NativeArray<float4> outHandleY,
            NativeArray<float4> inHandleX,
            NativeArray<float4> inHandleY)
        {
            return LottieMath.CubicBezierEasing(
                progress,
                outHandleX[keyframe][component],
                outHandleY[keyframe][component],
                inHandleX[keyframe][component],
                inHandleY[keyframe][component]);
        }
    }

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

    [BurstCompile]
    internal struct LottieEvaluateScalarJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<LottieKeyframeStream> Streams;
        [ReadOnly] public NativeArray<float> Times;
        [ReadOnly] public NativeArray<byte> HoldFlags;
        [ReadOnly] public NativeArray<float4> OutHandleX;
        [ReadOnly] public NativeArray<float4> OutHandleY;
        [ReadOnly] public NativeArray<float4> InHandleX;
        [ReadOnly] public NativeArray<float4> InHandleY;
        [ReadOnly] public NativeArray<float> Values;
        [WriteOnly] public NativeArray<float> Output;
        public float Frame;

        public void Execute(int index)
        {
            Output[index] = LottieKeyframeEvaluation.EvaluateScalar(
                Streams[index],
                Frame,
                Times,
                HoldFlags,
                OutHandleX,
                OutHandleY,
                InHandleX,
                InHandleY,
                Values);
        }

        internal void ExecuteSingleThreaded()
        {
            for (int index = 0; index < Streams.Length; index++)
                Execute(index);
        }
    }

    [BurstCompile]
    internal struct LottieEvaluateFloat2Job : IJobParallelFor
    {
        [ReadOnly] public NativeArray<LottieKeyframeStream> Streams;
        [ReadOnly] public NativeArray<float> Times;
        [ReadOnly] public NativeArray<byte> HoldFlags;
        [ReadOnly] public NativeArray<float4> OutHandleX;
        [ReadOnly] public NativeArray<float4> OutHandleY;
        [ReadOnly] public NativeArray<float4> InHandleX;
        [ReadOnly] public NativeArray<float4> InHandleY;
        [ReadOnly] public NativeArray<float2> SpatialOutTangents;
        [ReadOnly] public NativeArray<float2> SpatialInTangents;
        [ReadOnly] public NativeArray<float2> Values;
        [WriteOnly] public NativeArray<float2> Output;
        public float Frame;

        public void Execute(int index)
        {
            Output[index] = LottieKeyframeEvaluation.EvaluateFloat2(
                Streams[index],
                Frame,
                Times,
                HoldFlags,
                OutHandleX,
                OutHandleY,
                InHandleX,
                InHandleY,
                SpatialOutTangents,
                SpatialInTangents,
                Values);
        }

        internal void ExecuteSingleThreaded()
        {
            for (int index = 0; index < Streams.Length; index++)
                Execute(index);
        }
    }

    [BurstCompile]
    internal struct LottieEvaluateFloat4Job : IJobParallelFor
    {
        [ReadOnly] public NativeArray<LottieKeyframeStream> Streams;
        [ReadOnly] public NativeArray<float> Times;
        [ReadOnly] public NativeArray<byte> HoldFlags;
        [ReadOnly] public NativeArray<float4> OutHandleX;
        [ReadOnly] public NativeArray<float4> OutHandleY;
        [ReadOnly] public NativeArray<float4> InHandleX;
        [ReadOnly] public NativeArray<float4> InHandleY;
        [ReadOnly] public NativeArray<float4> Values;
        [WriteOnly] public NativeArray<float4> Output;
        public float Frame;

        public void Execute(int index)
        {
            Output[index] = LottieKeyframeEvaluation.EvaluateFloat4(
                Streams[index],
                Frame,
                Times,
                HoldFlags,
                OutHandleX,
                OutHandleY,
                InHandleX,
                InHandleY,
                Values);
        }

        internal void ExecuteSingleThreaded()
        {
            for (int index = 0; index < Streams.Length; index++)
                Execute(index);
        }
    }
}
