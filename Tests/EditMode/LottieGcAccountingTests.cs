using System;
using NUnit.Framework;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieGcAccountingTests
    {
        [Test]
        public void AllocationAccountingMeasuresDeliberateAllocation()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            var payload = new byte[1 << 20];
            long measured = GC.GetAllocatedBytesForCurrentThread() - before;
            GC.KeepAlive(payload);

            if (measured < 1 << 20)
            {
                Assert.That(
                    LottieGcAccounting.IsAvailable,
                    Is.False,
                    "The accounting guard reports available, but a deliberate 1 MB " +
                    "allocation was not observed.");
                Assert.Ignore(
                    "GC.GetAllocatedBytesForCurrentThread did not observe a deliberate 1 MB " +
                    "allocation. Allocation accounting is dead in this runtime, so every " +
                    "zero-GC assertion in these suites is reported as Ignored rather than " +
                    "measured; treat \"0 B GC\" results from this environment as unproven.");
            }

            Assert.That(measured, Is.GreaterThanOrEqualTo(1 << 20));
            Assert.That(
                LottieGcAccounting.IsAvailable,
                Is.True,
                "A deliberate 1 MB allocation was observed, but the accounting guard " +
                "reports unavailable.");
        }
    }
}
