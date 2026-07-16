using NUnit.Framework;
using UnityEngine;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieOpenUrlPolicyTests
    {
        [Test]
        public void DefaultsRequireInteractionAndDenyEveryUrl()
        {
            var policy = new LottieOpenUrlPolicy();

            Assert.That(policy.RequireUserInteraction, Is.True);
            Assert.That(policy.AllowedPatternCount, Is.Zero);
            Assert.That(policy.AllowedPatterns.Length, Is.Zero);

            Assert.That(
                policy.TryAuthorize(
                    "https://example.com/path",
                    false,
                    out string normalized,
                    out string failure),
                Is.False);
            Assert.That(normalized, Is.EqualTo("https://example.com/path"));
            StringAssert.Contains("trusted user interaction", failure);

            Assert.That(
                policy.TryAuthorize(
                    "https://example.com/path",
                    true,
                    out normalized,
                    out failure),
                Is.False);
            Assert.That(normalized, Is.EqualTo("https://example.com/path"));
            StringAssert.Contains("allowlist is empty", failure);
        }

        [Test]
        public void ConfigureIsTransactionalAndOwnsItsPatternArray()
        {
            var policy = new LottieOpenUrlPolicy();
            var source = new[]
            {
                "HTTPS://EXAMPLE.COM/Exact",
                "*.Example.com/*"
            };

            Assert.That(policy.TryConfigure(false, source, out string failure), Is.True, failure);
            source[0] = "*";

            Assert.That(policy.RequireUserInteraction, Is.False);
            Assert.That(policy.AllowedPatternCount, Is.EqualTo(2));
            Assert.That(policy.AllowedPatterns[0], Is.EqualTo("https://example.com/Exact"));
            Assert.That(policy.AllowedPatterns[1], Is.EqualTo("*.example.com/*"));

            Assert.That(
                policy.TryConfigure(true, new[] { "https://good.example/", "javascript:*" }, out failure),
                Is.False);
            StringAssert.Contains("index 1", failure);
            Assert.That(policy.RequireUserInteraction, Is.False);
            Assert.That(policy.AllowedPatternCount, Is.EqualTo(2));
            Assert.That(policy.AllowedPatterns[0], Is.EqualTo("https://example.com/Exact"));
        }

        [Test]
        public void ExactPatternsMatchNormalizedUrlComponentsOnly()
        {
            var policy = new LottieOpenUrlPolicy();
            Assert.That(
                policy.TryConfigure(
                    false,
                    new[] { "https://Example.com:443/Case?value=One" },
                    out string failure),
                Is.True,
                failure);

            Assert.That(
                policy.TryAuthorize(
                    "HTTPS://EXAMPLE.COM/Case?value=One",
                    false,
                    out string normalized,
                    out failure),
                Is.True,
                failure);
            Assert.That(normalized, Is.EqualTo("https://example.com/Case?value=One"));

            Assert.That(
                policy.TryAuthorize(
                    "http://example.com/Case?value=One",
                    false,
                    out _,
                    out _),
                Is.False);
            Assert.That(
                policy.TryAuthorize(
                    "https://example.com/case?value=One",
                    false,
                    out _,
                    out _),
                Is.False);
            Assert.That(
                policy.TryAuthorize(
                    "https://example.com/Case?value=Two",
                    false,
                    out _,
                    out _),
                Is.False);
        }

        [Test]
        public void WildcardHostMatchesOnlyTheConfiguredDnsBoundary()
        {
            var policy = new LottieOpenUrlPolicy();
            Assert.That(
                policy.TryConfigure(false, new[] { "*.example.com/*" }, out string failure),
                Is.True,
                failure);

            Assert.That(
                policy.TryAuthorize("https://example.com", false, out _, out failure),
                Is.True,
                failure);
            Assert.That(
                policy.TryAuthorize("http://api.example.com/path", false, out _, out failure),
                Is.True,
                failure);
            Assert.That(
                policy.TryAuthorize("https://deep.api.example.com/path", false, out _, out failure),
                Is.True,
                failure);

            Assert.That(
                policy.TryAuthorize("https://notexample.com/path", false, out _, out _),
                Is.False);
            Assert.That(
                policy.TryAuthorize("https://example.com.evil/path", false, out _, out _),
                Is.False);
            Assert.That(
                policy.TryAuthorize("https://api.example.com.evil/path", false, out _, out _),
                Is.False);
            Assert.That(
                policy.TryAuthorize("https://api.example.com:8443/path", false, out _, out _),
                Is.False);
        }

        [Test]
        public void PathWildcardsAreDeterministicAndCaseSensitive()
        {
            var policy = new LottieOpenUrlPolicy();
            Assert.That(
                policy.TryConfigure(
                    false,
                    new[] { "https://example.com/v*/users/*/profile" },
                    out string failure),
                Is.True,
                failure);

            Assert.That(
                policy.TryAuthorize(
                    "https://example.com/v2/users/alice/profile",
                    false,
                    out _,
                    out failure),
                Is.True,
                failure);
            Assert.That(
                policy.TryAuthorize(
                    "https://example.com/v2/users/a/b/profile",
                    false,
                    out _,
                    out failure),
                Is.True,
                failure);
            Assert.That(
                policy.TryAuthorize(
                    "https://example.com/V2/users/alice/profile",
                    false,
                    out _,
                    out _),
                Is.False);
            Assert.That(
                policy.TryAuthorize(
                    "https://example.com/v2/users/alice/settings",
                    false,
                    out _,
                    out _),
                Is.False);
        }

        [Test]
        public void FullWildcardStillRejectsUnsafeUrls()
        {
            var policy = new LottieOpenUrlPolicy();
            Assert.That(policy.TryConfigure(false, new[] { "*" }, out string failure), Is.True, failure);

            Assert.That(
                policy.TryAuthorize(
                    "HTTP://EXAMPLE.COM:80/path",
                    false,
                    out string normalized,
                    out failure),
                Is.True,
                failure);
            Assert.That(normalized, Is.EqualTo("http://example.com/path"));

            AssertBlocked(policy, "javascript:alert(1)");
            AssertBlocked(policy, "data:text/html,hello");
            AssertBlocked(policy, "file:///tmp/page.html");
            AssertBlocked(policy, "mailto:user@example.com");
            AssertBlocked(policy, "example.com/path");
            AssertBlocked(policy, "https://user:password@example.com/path");
            AssertBlocked(policy, "https://example.com\\@evil.test/path");
            AssertBlocked(policy, "https://example.com/%0d%0aHeader:value");
            AssertBlocked(policy, " https://example.com/path");
            AssertBlocked(policy, "https://example.com%2fevil.test/path");
            AssertBlocked(policy, "https://");
        }

        [Test]
        public void TrustedInteractionRequirementUsesCallerProvenance()
        {
            var policy = new LottieOpenUrlPolicy();
            Assert.That(policy.TryConfigure(true, new[] { "*" }, out string failure), Is.True, failure);

            Assert.That(
                policy.TryAuthorize(
                    "https://example.com/path",
                    false,
                    out string normalized,
                    out failure),
                Is.False);
            Assert.That(normalized, Is.EqualTo("https://example.com/path"));
            StringAssert.Contains("trusted user interaction", failure);

            Assert.That(
                policy.TryAuthorize(
                    "https://example.com/path",
                    true,
                    out normalized,
                    out failure),
                Is.True,
                failure);
            Assert.That(normalized, Is.EqualTo("https://example.com/path"));
        }

        [Test]
        public void JsonSerializationPreservesValidatedPolicyState()
        {
            var policy = new LottieOpenUrlPolicy();
            Assert.That(
                policy.TryConfigure(false, new[] { "*.example.com/*" }, out string failure),
                Is.True,
                failure);

            string json = JsonUtility.ToJson(policy);
            LottieOpenUrlPolicy restored = JsonUtility.FromJson<LottieOpenUrlPolicy>(json);

            Assert.That(restored.RequireUserInteraction, Is.False);
            Assert.That(restored.AllowedPatternCount, Is.EqualTo(1));
            Assert.That(restored.AllowedPatterns[0], Is.EqualTo("*.example.com/*"));
            Assert.That(
                restored.TryAuthorize(
                    "https://sub.example.com/path",
                    false,
                    out _,
                    out failure),
                Is.True,
                failure);
        }

        [TestCase("")]
        [TestCase("javascript://example.com")]
        [TestCase("https://user@example.com")]
        [TestCase("foo.*.example.com/*")]
        [TestCase("*.example.com\\/*")]
        [TestCase("*.example.com/%0a")]
        public void InvalidPatternsAreRejected(string pattern)
        {
            var policy = new LottieOpenUrlPolicy();

            Assert.That(
                policy.TryConfigure(false, new[] { pattern }, out string failure),
                Is.False);
            Assert.That(failure, Is.Not.Empty);
            Assert.That(policy.RequireUserInteraction, Is.True);
            Assert.That(policy.AllowedPatternCount, Is.Zero);
        }

        private static void AssertBlocked(LottieOpenUrlPolicy policy, string url)
        {
            Assert.That(
                policy.TryAuthorize(url, true, out string normalized, out string failure),
                Is.False,
                url);
            Assert.That(normalized, Is.Empty, url);
            Assert.That(failure, Is.Not.Empty, url);
        }
    }
}
