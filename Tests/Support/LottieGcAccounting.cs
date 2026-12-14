using System;
using NUnit.Framework;

namespace BabyCheese.Lottie.Tests
{
    /// <summary>
    /// Guards zero-allocation assertions against runtimes where
    /// <see cref="GC.GetAllocatedBytesForCurrentThread"/> is non-functional and
    /// returns 0 unconditionally (observed on the Unity 6000.3 editor Mono
    /// runtime). On such runtimes a plain <c>Assert.That(allocated, Is.Zero)</c>
    /// passes vacuously; this class turns that silent false pass into an
    /// explicit Ignored result.
    /// </summary>
    public static class LottieGcAccounting
    {
        private const int ProbeBytes = 1 << 20;

        private static bool? available;

        /// <summary>
        /// True when a deliberate 1 MB allocation is visible to
        /// <see cref="GC.GetAllocatedBytesForCurrentThread"/>. Probed once per
        /// domain load.
        /// </summary>
        public static bool IsAvailable
        {
            get
            {
                if (!available.HasValue)
                    available = ProbeMeasuresDeliberateAllocation();
                return available.Value;
            }
        }

        /// <summary>
        /// Asserts the measured delta is zero, or marks the test Ignored when
        /// the runtime cannot measure allocations at all.
        /// </summary>
        public static void AssertZeroAllocations(long allocated, string message)
        {
            if (!IsAvailable)
            {
                Assert.Ignore(
                    "GC.GetAllocatedBytesForCurrentThread reported 0 bytes for a deliberate " +
                    "1 MB allocation; allocation accounting is unavailable in this runtime, " +
                    "so this zero-allocation assertion cannot be evaluated: " + message);
            }
            Assert.That(allocated, Is.Zero, message);
        }

        private static bool ProbeMeasuresDeliberateAllocation()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            var chunks = new byte[16][];
            for (var index = 0; index < chunks.Length; index++)
                chunks[index] = new byte[ProbeBytes / chunks.Length];
            long measured = GC.GetAllocatedBytesForCurrentThread() - before;
            GC.KeepAlive(chunks);
            return measured >= ProbeBytes;
        }
    }
}
