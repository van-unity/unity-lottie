using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieEvaluationJobTests
    {
        [Test]
        public void KeyframeStreamDescriptorIsBlittable()
        {
            Assert.That(UnsafeUtility.IsBlittable<LottieKeyframeStream>(), Is.True);
        }

        [Test]
        public void ScalarJobMatchesHoldEasingEndpointsAndSingleThreadedPath()
        {
            using var streams = new NativeArray<LottieKeyframeStream>(
                new[]
                {
                    new LottieKeyframeStream(0, 2),
                    new LottieKeyframeStream(2, 2)
                },
                Allocator.TempJob);
            using var times = new NativeArray<float>(new[] { 0f, 10f, 0f, 10f }, Allocator.TempJob);
            using var holds = new NativeArray<byte>(new byte[] { 1, 0, 0, 0 }, Allocator.TempJob);
            using var outX = CreateHandleArray(4, 1f / 3f, 2, 0.42f);
            using var outY = CreateHandleArray(4, 1f / 3f, 2, 0f);
            using var inX = CreateHandleArray(4, 2f / 3f, 2, 1f);
            using var inY = CreateHandleArray(4, 2f / 3f, 2, 1f);
            using var values = new NativeArray<float>(new[] { 10f, 30f, 0f, 100f }, Allocator.TempJob);
            using var direct = new NativeArray<float>(2, Allocator.TempJob);
            using var scheduled = new NativeArray<float>(2, Allocator.TempJob);

            var directJob = new LottieEvaluateScalarJob
            {
                Streams = streams,
                Times = times,
                HoldFlags = holds,
                OutHandleX = outX,
                OutHandleY = outY,
                InHandleX = inX,
                InHandleY = inY,
                Values = values,
                Output = direct,
                Frame = 5f
            };
            directJob.ExecuteSingleThreaded();

            var scheduledJob = directJob;
            scheduledJob.Output = scheduled;
            scheduledJob.Schedule(streams.Length, 1).Complete();

            float easedOpacity = LottieMath.Interpolate(
                0f, 100f, 0.5f, false, 0.42f, 0f, 1f, 1f);
            Assert.That(direct[0], Is.EqualTo(10f));
            Assert.That(direct[1], Is.EqualTo(easedOpacity).Within(1e-5f));
            Assert.That(scheduled[0], Is.EqualTo(direct[0]));
            Assert.That(scheduled[1], Is.EqualTo(direct[1]).Within(1e-5f));

            directJob.Frame = 0f;
            directJob.ExecuteSingleThreaded();
            Assert.That(direct[0], Is.EqualTo(10f));
            Assert.That(direct[1], Is.EqualTo(0f));

            directJob.Frame = 10f;
            directJob.ExecuteSingleThreaded();
            Assert.That(direct[0], Is.EqualTo(30f));
            Assert.That(direct[1], Is.EqualTo(100f));
        }

        [Test]
        public void Float2JobEvaluatesSpatialBezierInScheduledAndSingleThreadedPaths()
        {
            using var streams = new NativeArray<LottieKeyframeStream>(
                new[]
                {
                    new LottieKeyframeStream(
                        0,
                        2,
                        LottieKeyframeStreamFlags.SpatialTangents)
                },
                Allocator.TempJob);
            using var times = new NativeArray<float>(new[] { 0f, 10f }, Allocator.TempJob);
            using var holds = new NativeArray<byte>(2, Allocator.TempJob, NativeArrayOptions.ClearMemory);
            using var outX = CreateHandleArray(2, 1f / 3f);
            using var outY = CreateHandleArray(2, 1f / 3f);
            using var inX = CreateHandleArray(2, 2f / 3f);
            using var inY = CreateHandleArray(2, 2f / 3f);
            using var spatialOut = new NativeArray<float2>(
                new[] { new float2(1f, 0f), float2.zero },
                Allocator.TempJob);
            using var spatialIn = new NativeArray<float2>(
                new[] { new float2(-1f, 0f), float2.zero },
                Allocator.TempJob);
            using var values = new NativeArray<float2>(
                new[] { new float2(0f, 0f), new float2(2f, 1f) },
                Allocator.TempJob);
            using var direct = new NativeArray<float2>(1, Allocator.TempJob);
            using var scheduled = new NativeArray<float2>(1, Allocator.TempJob);

            var directJob = new LottieEvaluateFloat2Job
            {
                Streams = streams,
                Times = times,
                HoldFlags = holds,
                OutHandleX = outX,
                OutHandleY = outY,
                InHandleX = inX,
                InHandleY = inY,
                SpatialOutTangents = spatialOut,
                SpatialInTangents = spatialIn,
                Values = values,
                Output = direct,
                Frame = 5f
            };
            directJob.ExecuteSingleThreaded();

            var scheduledJob = directJob;
            scheduledJob.Output = scheduled;
            scheduledJob.Schedule(1, 1).Complete();

            AssertFloat2(direct[0], new float2(1f, 0.5f));
            AssertFloat2(scheduled[0], direct[0]);

            directJob.Frame = -1f;
            directJob.ExecuteSingleThreaded();
            AssertFloat2(direct[0], values[0]);
            directJob.Frame = 11f;
            directJob.ExecuteSingleThreaded();
            AssertFloat2(direct[0], values[1]);
        }

        [Test]
        public void Float4JobInterpolatesColorAndAlphaAtTheMidpoint()
        {
            using var streams = new NativeArray<LottieKeyframeStream>(
                new[] { new LottieKeyframeStream(0, 2) },
                Allocator.TempJob);
            using var times = new NativeArray<float>(new[] { 0f, 20f }, Allocator.TempJob);
            using var holds = new NativeArray<byte>(2, Allocator.TempJob, NativeArrayOptions.ClearMemory);
            using var outX = CreateHandleArray(2, 1f / 3f);
            using var outY = CreateHandleArray(2, 1f / 3f);
            using var inX = CreateHandleArray(2, 2f / 3f);
            using var inY = CreateHandleArray(2, 2f / 3f);
            using var values = new NativeArray<float4>(
                new[] { new float4(1f, 0f, 0f, 1f), new float4(0f, 0f, 1f, 0.5f) },
                Allocator.TempJob);
            using var direct = new NativeArray<float4>(1, Allocator.TempJob);
            using var scheduled = new NativeArray<float4>(1, Allocator.TempJob);

            var directJob = new LottieEvaluateFloat4Job
            {
                Streams = streams,
                Times = times,
                HoldFlags = holds,
                OutHandleX = outX,
                OutHandleY = outY,
                InHandleX = inX,
                InHandleY = inY,
                Values = values,
                Output = direct,
                Frame = 10f
            };
            directJob.ExecuteSingleThreaded();

            var scheduledJob = directJob;
            scheduledJob.Output = scheduled;
            scheduledJob.Schedule(1, 1).Complete();

            AssertFloat4(direct[0], new float4(0.5f, 0f, 0.5f, 0.75f));
            AssertFloat4(scheduled[0], direct[0]);
        }

        [Test]
        public void TransformJobComposesParentsWithoutDependingOnWorkerOrder()
        {
            using var anchors = new NativeArray<float2>(
                new[] { new float2(1f, 0f), float2.zero, float2.zero },
                Allocator.TempJob);
            using var positions = new NativeArray<float2>(
                new[] { new float2(10f, 5f), new float2(2f, 0f), new float2(0f, 3f) },
                Allocator.TempJob);
            using var rotations = new NativeArray<float>(new[] { 90f, 0f, 0f }, Allocator.TempJob);
            using var scales = new NativeArray<float2>(
                new[] { new float2(100f), new float2(200f, 100f), new float2(100f) },
                Allocator.TempJob);
            using var skews = new NativeArray<float>(3, Allocator.TempJob, NativeArrayOptions.ClearMemory);
            using var skewAxes = new NativeArray<float>(3, Allocator.TempJob, NativeArrayOptions.ClearMemory);
            using var parents = new NativeArray<int>(new[] { -1, 0, 1 }, Allocator.TempJob);
            using var direct = new NativeArray<float3x3>(3, Allocator.TempJob);
            using var scheduled = new NativeArray<float3x3>(3, Allocator.TempJob);

            var directJob = new LottieComposeTransformsJob
            {
                Anchors = anchors,
                Positions = positions,
                Rotations = rotations,
                Scales = scales,
                Skews = skews,
                SkewAxes = skewAxes,
                ParentIndices = parents,
                WorldTransforms = direct
            };
            directJob.ExecuteSingleThreaded();

            var scheduledJob = directJob;
            scheduledJob.WorldTransforms = scheduled;
            scheduledJob.Schedule(parents.Length, 1).Complete();

            float3x3 root = LottieMath.Compose2D(
                anchors[0], positions[0], rotations[0], scales[0], skews[0], skewAxes[0]);
            float3x3 child = LottieMath.Compose2D(
                anchors[1], positions[1], rotations[1], scales[1], skews[1], skewAxes[1]);
            float3x3 grandchild = LottieMath.Compose2D(
                anchors[2], positions[2], rotations[2], scales[2], skews[2], skewAxes[2]);
            float3x3 expectedChild = math.mul(root, child);
            float3x3 expectedGrandchild = math.mul(expectedChild, grandchild);

            AssertMatrix(direct[0], root);
            AssertMatrix(direct[1], expectedChild);
            AssertMatrix(direct[2], expectedGrandchild);
            AssertMatrix(scheduled[0], direct[0]);
            AssertMatrix(scheduled[1], direct[1]);
            AssertMatrix(scheduled[2], direct[2]);
        }

        private static NativeArray<float4> CreateHandleArray(
            int length,
            float value,
            int overrideIndex = -1,
            float overrideValue = 0f)
        {
            var values = new float4[length];
            for (int index = 0; index < values.Length; index++)
                values[index] = new float4(index == overrideIndex ? overrideValue : value);
            return new NativeArray<float4>(values, Allocator.TempJob);
        }

        private static void AssertFloat2(float2 actual, float2 expected, float tolerance = 1e-5f)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(tolerance));
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(tolerance));
        }

        private static void AssertFloat4(float4 actual, float4 expected, float tolerance = 1e-5f)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(tolerance));
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(tolerance));
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(tolerance));
            Assert.That(actual.w, Is.EqualTo(expected.w).Within(tolerance));
        }

        private static void AssertMatrix(float3x3 actual, float3x3 expected, float tolerance = 1e-5f)
        {
            AssertFloat3(actual.c0, expected.c0, tolerance);
            AssertFloat3(actual.c1, expected.c1, tolerance);
            AssertFloat3(actual.c2, expected.c2, tolerance);
        }

        private static void AssertFloat3(float3 actual, float3 expected, float tolerance)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(tolerance));
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(tolerance));
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(tolerance));
        }
    }
}
