using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieMathTests
    {
        [Test]
        public void CubicBezierEasing_ReturnsExactEndpointsAndClampsProgress()
        {
            Assert.That(LottieMath.CubicBezierEasing(-1f, 0.42f, 0f, 0.58f, 1f), Is.EqualTo(0f));
            Assert.That(LottieMath.CubicBezierEasing(0f, 0.42f, 0f, 0.58f, 1f), Is.EqualTo(0f));
            Assert.That(LottieMath.CubicBezierEasing(1f, 0.42f, 0f, 0.58f, 1f), Is.EqualTo(1f));
            Assert.That(LottieMath.CubicBezierEasing(2f, 0.42f, 0f, 0.58f, 1f), Is.EqualTo(1f));
        }

        [TestCase(0.0001f)]
        [TestCase(0.25f)]
        [TestCase(0.5f)]
        [TestCase(0.9f)]
        public void CubicBezierEasing_HandlesLinearCurvesWithFlatEndpointDerivatives(float progress)
        {
            float value = LottieMath.CubicBezierEasing(progress, 0f, 0f, 1f, 1f);

            Assert.That(value, Is.EqualTo(progress).Within(2e-5f));
        }

        [Test]
        public void CubicBezierEasing_FallsBackToBracketedSolveAndPreservesOvershoot()
        {
            // With x controls at zero, x(u) = u^3. At x = 0.125, u = 0.5 and y = 0.5.
            float flatHandleValue = LottieMath.CubicBezierEasing(0.125f, 0f, 0f, 0f, 1f);
            float overshootValue = LottieMath.CubicBezierEasing(0.5f, 0.3f, 1.5f, 0.7f, 1.5f);

            Assert.That(flatHandleValue, Is.EqualTo(0.5f).Within(2e-5f));
            Assert.That(overshootValue, Is.EqualTo(1.25f).Within(2e-5f));
        }

        [Test]
        public void Interpolate_UsesEasingAndHonorsHoldUntilTheNextKeyframe()
        {
            float eased = LottieMath.Interpolate(10f, 30f, 0.5f, false, 0.42f, 0f, 1f, 1f);
            float held = LottieMath.Interpolate(10f, 30f, 0.999f, true, 0f, 0f, 1f, 1f);
            float next = LottieMath.Interpolate(10f, 30f, 1f, true, 0f, 0f, 1f, 1f);

            Assert.That(eased, Is.GreaterThan(10f).And.LessThan(20f));
            Assert.That(held, Is.EqualTo(10f));
            Assert.That(next, Is.EqualTo(30f));
        }

        [Test]
        public void SpatialBezier_UsesAbsoluteControlPointsAndReturnsEndpoints()
        {
            float2 p0 = new float2(0f, 0f);
            float2 p1 = new float2(1f, 0f);
            float2 p2 = new float2(1f, 1f);
            float2 p3 = new float2(2f, 1f);

            AssertFloat2(LottieMath.SpatialBezier(p0, p1, p2, p3, 0f), p0);
            AssertFloat2(LottieMath.SpatialBezier(p0, p1, p2, p3, 0.5f), new float2(1f, 0.5f));
            AssertFloat2(LottieMath.SpatialBezier(p0, p1, p2, p3, 1f), p3);
        }

        [Test]
        public void Compose2D_MapsAnchorToPositionThenAppliesScaleAndRotation()
        {
            float2 anchor = new float2(1f, 2f);
            float2 position = new float2(10f, 20f);
            float3x3 matrix = LottieMath.Compose2D(
                anchor,
                position,
                90f,
                new float2(200f, 50f),
                0f,
                0f);

            AssertFloat2(Transform(matrix, anchor), position);
            AssertFloat2(Transform(matrix, anchor + new float2(1f, 0f)), new float2(10f, 22f));
            AssertFloat2(Transform(matrix, anchor + new float2(0f, 2f)), new float2(9f, 20f));
        }

        [Test]
        public void Compose2D_MatchesLottieSkewDirectionAndAxis()
        {
            float3x3 xAxisSkew = LottieMath.Compose2D(
                float2.zero,
                float2.zero,
                0f,
                new float2(100f, 100f),
                45f,
                0f);
            float3x3 yAxisSkew = LottieMath.Compose2D(
                float2.zero,
                float2.zero,
                0f,
                new float2(100f, 100f),
                45f,
                90f);

            AssertFloat2(Transform(xAxisSkew, new float2(0f, 1f)), new float2(-1f, 1f));
            AssertFloat2(Transform(yAxisSkew, new float2(1f, 0f)), new float2(1f, 1f));
        }

        [Test]
        public void FlattenCubic_LeavesStraightCurvesAsOneSegmentAndAvoidsDuplicateJoints()
        {
            var points = new NativeList<float2>(8, Allocator.Temp);
            try
            {
                LottieMath.FlattenCubic(
                    new float2(0f, 0f),
                    new float2(0.25f, 0f),
                    new float2(0.75f, 0f),
                    new float2(1f, 0f),
                    0.001f,
                    ref points);
                LottieMath.FlattenCubic(
                    new float2(1f, 0f),
                    new float2(1.25f, 0f),
                    new float2(1.75f, 0f),
                    new float2(2f, 0f),
                    0.001f,
                    ref points);

                Assert.That(points.Length, Is.EqualTo(3));
                AssertFloat2(points[0], new float2(0f, 0f));
                AssertFloat2(points[1], new float2(1f, 0f));
                AssertFloat2(points[2], new float2(2f, 0f));
            }
            finally
            {
                points.Dispose();
            }
        }

        [Test]
        public void FlattenCubic_StaysWithinRequestedGeometricError()
        {
            float2 p0 = new float2(0f, 0f);
            float2 p1 = new float2(0f, 1f);
            float2 p2 = new float2(1f, 1f);
            float2 p3 = new float2(1f, 0f);
            const float tolerance = 0.01f;
            var points = new NativeList<float2>(256, Allocator.Temp);
            try
            {
                LottieMath.FlattenCubic(p0, p1, p2, p3, tolerance, ref points);

                Assert.That(points.Length, Is.GreaterThan(2));
                float maximumError = 0f;
                for (int sample = 0; sample <= 512; sample++)
                {
                    float2 curvePoint = LottieMath.SpatialBezier(p0, p1, p2, p3, sample / 512f);
                    float nearestSquared = float.MaxValue;
                    for (int segment = 1; segment < points.Length; segment++)
                    {
                        float distanceSquared = DistanceToSegmentSquared(
                            curvePoint,
                            points[segment - 1],
                            points[segment]);
                        nearestSquared = math.min(nearestSquared, distanceSquared);
                    }

                    maximumError = math.max(maximumError, math.sqrt(nearestSquared));
                }

                Assert.That(maximumError, Is.LessThanOrEqualTo(tolerance));
            }
            finally
            {
                points.Dispose();
            }
        }

        [Test]
        public void MathCore_DoesNotAllocateManagedMemoryAfterWarmup()
        {
            var points = new NativeList<float2>(256, Allocator.Temp);
            try
            {
                ExerciseMath(ref points, 1);
                points.Clear();
                long before = GC.GetAllocatedBytesForCurrentThread();

                float result = ExerciseMath(ref points, 128);

                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.That(allocated, Is.Zero);
                Assert.That(float.IsNaN(result), Is.False);
            }
            finally
            {
                points.Dispose();
            }
        }

        private static float ExerciseMath(ref NativeList<float2> points, int iterations)
        {
            float result = 0f;
            for (int i = 0; i < iterations; i++)
            {
                result += LottieMath.CubicBezierEasing(0.37f, 0.42f, 0f, 0.58f, 1f);
                result += LottieMath.Interpolate(1f, 3f, 0.37f, false, 0.42f, 0f, 0.58f, 1f);
                result += LottieMath.SpatialBezier(
                    float2.zero,
                    new float2(0f, 1f),
                    new float2(1f, 1f),
                    new float2(1f, 0f),
                    0.37f).x;
                result += LottieMath.Compose2D(
                    new float2(1f, 2f),
                    new float2(3f, 4f),
                    15f,
                    new float2(100f, 100f),
                    5f,
                    20f).c0.x;

                points.Clear();
                LottieMath.FlattenCubic(
                    float2.zero,
                    new float2(0f, 1f),
                    new float2(1f, 1f),
                    new float2(1f, 0f),
                    0.02f,
                    ref points);
                result += points.Length;
            }

            return result;
        }

        private static float2 Transform(float3x3 matrix, float2 point)
        {
            float3 transformed = math.mul(matrix, new float3(point, 1f));
            return transformed.xy;
        }

        private static void AssertFloat2(float2 actual, float2 expected, float tolerance = 1e-5f)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(tolerance));
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(tolerance));
        }

        private static float DistanceToSegmentSquared(float2 point, float2 start, float2 end)
        {
            float2 line = end - start;
            float lengthSquared = math.lengthsq(line);
            if (lengthSquared <= 1e-12f)
                return math.lengthsq(point - start);

            float projection = math.saturate(math.dot(point - start, line) / lengthSquared);
            return math.lengthsq(point - (start + line * projection));
        }
    }
}
