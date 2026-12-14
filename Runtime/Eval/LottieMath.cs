using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Mathematics;

namespace BabyCheese.Lottie
{
    [BurstCompile]
    internal static class LottieMath
    {
        private const float SolveTolerance = 1e-6f;
        private const int NewtonIterations = 8;
        private const int BisectionIterations = 20;

        /// <summary>Evaluates a CSS/Lottie cubic easing curve at normalized time.</summary>
        internal static float CubicBezierEasing(
            float progress,
            float outX,
            float outY,
            float inX,
            float inY)
        {
            progress = math.saturate(progress);
            if (progress <= 0f)
                return 0f;
            if (progress >= 1f)
                return 1f;

            // Lottie requires monotonic time handles. Clamping malformed input keeps the
            // inverse well-defined while preserving vertical overshoot on the value axis.
            outX = math.saturate(outX);
            inX = math.saturate(inX);

            float lower = 0f;
            float upper = 1f;
            float parameter = progress;

            for (int i = 0; i < NewtonIterations; i++)
            {
                float x = CubicCoordinate(outX, inX, parameter);
                float error = x - progress;
                if (math.abs(error) <= SolveTolerance)
                    return CubicCoordinate(outY, inY, parameter);

                if (error > 0f)
                    upper = parameter;
                else
                    lower = parameter;

                float derivative = CubicDerivative(outX, inX, parameter);
                float candidate = parameter;
                if (math.abs(derivative) > SolveTolerance)
                    candidate -= error / derivative;

                parameter = candidate > lower && candidate < upper
                    ? candidate
                    : (lower + upper) * 0.5f;
            }

            // Newton can become unstable around flat handles. The maintained bracket
            // guarantees deterministic convergence for those curves.
            for (int i = 0; i < BisectionIterations; i++)
            {
                parameter = (lower + upper) * 0.5f;
                float error = CubicCoordinate(outX, inX, parameter) - progress;
                if (math.abs(error) <= SolveTolerance)
                    break;

                if (error > 0f)
                    upper = parameter;
                else
                    lower = parameter;
            }

            return CubicCoordinate(outY, inY, parameter);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float2 SpatialBezier(float2 p0, float2 p1, float2 p2, float2 p3, float progress)
        {
            progress = math.saturate(progress);
            float inverse = 1f - progress;
            float inverseSquared = inverse * inverse;
            float progressSquared = progress * progress;
            return p0 * (inverseSquared * inverse)
                + p1 * (3f * inverseSquared * progress)
                + p2 * (3f * inverse * progressSquared)
                + p3 * (progressSquared * progress);
        }

        /// <summary>Composes a Lottie 2D transform in source-coordinate space.</summary>
        internal static float3x3 Compose2D(
            float2 anchor,
            float2 position,
            float rotationDegrees,
            float2 scalePercent,
            float skewDegrees,
            float skewAxisDegrees)
        {
            float3x3 matrix = Translation(-anchor);
            matrix = math.mul(Scale(scalePercent * 0.01f), matrix);

            if (math.abs(skewDegrees) > SolveTolerance)
            {
                float axisRadians = math.radians(skewAxisDegrees);
                float shear = -math.tan(math.radians(skewDegrees));
                float3x3 skew = math.mul(
                    math.mul(Rotation(-axisRadians), ShearX(shear)),
                    Rotation(axisRadians));
                matrix = math.mul(skew, matrix);
            }

            matrix = math.mul(Rotation(math.radians(rotationDegrees)), matrix);
            return math.mul(Translation(position), matrix);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float CubicCoordinate(float control1, float control2, float parameter)
        {
            float inverse = 1f - parameter;
            return 3f * inverse * inverse * parameter * control1
                + 3f * inverse * parameter * parameter * control2
                + parameter * parameter * parameter;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float CubicDerivative(float control1, float control2, float parameter)
        {
            float inverse = 1f - parameter;
            return 3f * inverse * inverse * control1
                + 6f * inverse * parameter * (control2 - control1)
                + 3f * parameter * parameter * (1f - control2);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float3x3 Translation(float2 value)
        {
            return new float3x3(
                new float3(1f, 0f, 0f),
                new float3(0f, 1f, 0f),
                new float3(value.x, value.y, 1f));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float3x3 Scale(float2 value)
        {
            return new float3x3(
                new float3(value.x, 0f, 0f),
                new float3(0f, value.y, 0f),
                new float3(0f, 0f, 1f));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float3x3 Rotation(float radians)
        {
            float cosine = math.cos(radians);
            float sine = math.sin(radians);
            return new float3x3(
                new float3(cosine, sine, 0f),
                new float3(-sine, cosine, 0f),
                new float3(0f, 0f, 1f));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float3x3 ShearX(float shear)
        {
            return new float3x3(
                new float3(1f, 0f, 0f),
                new float3(shear, 1f, 0f),
                new float3(0f, 0f, 1f));
        }
    }
}
