using System;
using UnityEngine;

namespace BabyCheese.Lottie
{
    /// <summary>
    /// Owns the default-deny security policy applied to dotLottie OpenUrl actions.
    /// The host remains responsible for performing any authorized platform operation.
    /// </summary>
    [Serializable]
    public sealed class LottieOpenUrlPolicy
    {
        [SerializeField] private bool requireUserInteraction = true;
        [SerializeField] private string[] allowedPatterns = Array.Empty<string>();

        /// <summary>
        /// Whether authorization requires provenance from an eligible trusted interaction.
        /// </summary>
        public bool RequireUserInteraction => requireUserInteraction;

        /// <summary>
        /// The number of configured allowlist patterns.
        /// </summary>
        public int AllowedPatternCount => allowedPatterns?.Length ?? 0;

        /// <summary>
        /// The validated, normalized allowlist patterns in configuration order.
        /// </summary>
        public ReadOnlySpan<string> AllowedPatterns =>
            allowedPatterns ?? Array.Empty<string>();

        /// <summary>
        /// Replaces the policy only when every supplied pattern is valid. A null pattern array
        /// is treated as an empty allowlist and therefore denies every URL.
        /// </summary>
        public bool TryConfigure(
            bool require,
            string[] patterns,
            out string failure)
        {
            string[] source = patterns ?? Array.Empty<string>();
            string[] nextPatterns = source.Length == 0
                ? Array.Empty<string>()
                : new string[source.Length];

            for (var index = 0; index < source.Length; index++)
            {
                if (!TryParsePattern(
                        source[index],
                        out ParsedPattern parsed,
                        out string normalizedPattern,
                        out string patternFailure))
                {
                    failure =
                        $"OpenUrl allowlist pattern at index {index} is invalid: {patternFailure}";
                    return false;
                }

                nextPatterns[index] = parsed.IsFullWildcard ? "*" : normalizedPattern;
            }

            requireUserInteraction = require;
            allowedPatterns = nextPatterns;
            failure = string.Empty;
            return true;
        }

        internal bool TryAuthorize(
            string url,
            bool trustedUserInteraction,
            out string normalizedUrl,
            out string failure)
        {
            normalizedUrl = string.Empty;
            if (!TryParseAbsoluteUrl(url, out ParsedUrl parsedUrl, out failure))
                return false;

            normalizedUrl = parsedUrl.Normalized;
            if (requireUserInteraction && !trustedUserInteraction)
            {
                failure = "OpenUrl requires a trusted user interaction.";
                return false;
            }

            string[] patterns = allowedPatterns ?? Array.Empty<string>();
            if (patterns.Length == 0)
            {
                failure = "OpenUrl policy allowlist is empty.";
                return false;
            }

            var matched = false;
            for (var index = 0; index < patterns.Length; index++)
            {
                if (!TryParsePattern(
                        patterns[index],
                        out ParsedPattern pattern,
                        out _,
                        out string patternFailure))
                {
                    failure =
                        $"OpenUrl policy pattern at index {index} is invalid: {patternFailure}";
                    return false;
                }

                if (Matches(pattern, parsedUrl))
                    matched = true;
            }

            if (!matched)
            {
                failure = "URL is not allowed by the OpenUrl policy.";
                return false;
            }

            failure = string.Empty;
            return true;
        }

        private static bool TryParseAbsoluteUrl(
            string value,
            out ParsedUrl parsed,
            out string failure)
        {
            parsed = default;
            if (string.IsNullOrEmpty(value))
            {
                failure = "URL is empty.";
                return false;
            }

            if (!TryValidateText(value, "URL", out failure))
                return false;

            int schemeSeparator = value.IndexOf("://", StringComparison.Ordinal);
            if (schemeSeparator <= 0)
            {
                failure = "URL must be an absolute http or https URL.";
                return false;
            }

            string rawScheme = value.Substring(0, schemeSeparator);
            if (!rawScheme.Equals("http", StringComparison.OrdinalIgnoreCase) &&
                !rawScheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            {
                failure = "URL scheme must be http or https.";
                return false;
            }

            int authorityStart = schemeSeparator + 3;
            int authorityEnd = FindResourceStart(value, authorityStart);
            if (authorityEnd < 0)
                authorityEnd = value.Length;
            if (authorityEnd == authorityStart)
            {
                failure = "URL has no host.";
                return false;
            }

            string rawAuthority = value.Substring(
                authorityStart,
                authorityEnd - authorityStart);
            if (rawAuthority.IndexOf('@') >= 0)
            {
                failure = "URL credentials are not allowed.";
                return false;
            }
            if (rawAuthority.IndexOf('%') >= 0)
            {
                failure = "URL host must not contain percent escapes.";
                return false;
            }

            if (!Uri.TryCreate(value, UriKind.Absolute, out Uri uri) ||
                !uri.IsAbsoluteUri)
            {
                failure = "URL is malformed.";
                return false;
            }

            if (!uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) &&
                !uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            {
                failure = "URL scheme must be http or https.";
                return false;
            }
            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                failure = "URL credentials are not allowed.";
                return false;
            }
            if (string.IsNullOrEmpty(uri.Host) ||
                uri.HostNameType == UriHostNameType.Unknown)
            {
                failure = "URL host is invalid.";
                return false;
            }

            string host;
            try
            {
                host = uri.IdnHost.Trim('[', ']').ToLowerInvariant();
            }
            catch (UriFormatException)
            {
                failure = "URL host is invalid.";
                return false;
            }

            if (string.IsNullOrEmpty(host) || host.EndsWith(".", StringComparison.Ordinal))
            {
                failure = "URL host is invalid.";
                return false;
            }

            string scheme = uri.Scheme.ToLowerInvariant();
            string displayHost = uri.HostNameType == UriHostNameType.IPv6
                ? $"[{host}]"
                : host;
            string resource = uri.AbsolutePath + uri.Query + uri.Fragment;
            if (string.IsNullOrEmpty(resource))
                resource = "/";
            string port = uri.IsDefaultPort ? string.Empty : $":{uri.Port}";
            string normalized = $"{scheme}://{displayHost}{port}{resource}";

            parsed = new ParsedUrl(
                scheme,
                host,
                displayHost,
                uri.Port,
                uri.IsDefaultPort,
                uri.HostNameType,
                resource,
                normalized);
            failure = string.Empty;
            return true;
        }

        private static bool TryParsePattern(
            string value,
            out ParsedPattern parsed,
            out string normalized,
            out string failure)
        {
            parsed = default;
            normalized = string.Empty;
            if (string.IsNullOrEmpty(value))
            {
                failure = "Pattern is empty.";
                return false;
            }
            if (!TryValidateText(value, "Pattern", out failure))
                return false;
            if (value == "*")
            {
                parsed = ParsedPattern.FullWildcard;
                normalized = "*";
                failure = string.Empty;
                return true;
            }

            int schemeSeparator = value.IndexOf("://", StringComparison.Ordinal);
            int firstDelimiter = FindResourceStart(value, 0);
            bool hasScheme = schemeSeparator > 0 &&
                             (firstDelimiter < 0 || schemeSeparator < firstDelimiter);
            string scheme = string.Empty;
            int authorityStart = 0;
            if (hasScheme)
            {
                scheme = value.Substring(0, schemeSeparator).ToLowerInvariant();
                if (scheme != "http" && scheme != "https")
                {
                    failure = "Pattern scheme must be http or https.";
                    return false;
                }
                authorityStart = schemeSeparator + 3;
            }

            int authorityEnd = FindResourceStart(value, authorityStart);
            if (authorityEnd < 0)
                authorityEnd = value.Length;
            if (authorityEnd == authorityStart)
            {
                failure = "Pattern has no host.";
                return false;
            }

            string rawAuthority = value.Substring(
                authorityStart,
                authorityEnd - authorityStart);
            bool wildcardHost = rawAuthority.StartsWith("*.", StringComparison.Ordinal);
            string parseAuthority = wildcardHost
                ? rawAuthority.Substring(2)
                : rawAuthority;
            if (string.IsNullOrEmpty(parseAuthority) || parseAuthority.IndexOf('*') >= 0)
            {
                failure = "Pattern host wildcard must use the '*.example.com' form.";
                return false;
            }
            if (parseAuthority.IndexOf('@') >= 0)
            {
                failure = "Pattern credentials are not allowed.";
                return false;
            }
            if (parseAuthority.IndexOf('%') >= 0)
            {
                failure = "Pattern host must not contain percent escapes.";
                return false;
            }
            if (!TryReadExplicitPort(
                    parseAuthority,
                    out bool hasExplicitPort,
                    out failure))
            {
                return false;
            }

            string resource = authorityEnd < value.Length
                ? value.Substring(authorityEnd)
                : string.Empty;
            string parseScheme = hasScheme ? scheme : "https";
            string parseValue = $"{parseScheme}://{parseAuthority}{resource}";
            if (!TryParseAbsoluteUrl(parseValue, out ParsedUrl parsedUrl, out failure))
            {
                failure = $"Pattern URL is invalid: {failure}";
                return false;
            }
            if (wildcardHost && parsedUrl.HostNameType != UriHostNameType.Dns)
            {
                failure = "Pattern host wildcard requires a DNS host name.";
                return false;
            }

            int explicitPort = hasExplicitPort ? parsedUrl.Port : -1;
            string schemePrefix = hasScheme ? $"{scheme}://" : string.Empty;
            string hostPrefix = wildcardHost ? "*." : string.Empty;
            string portSuffix = hasExplicitPort ? $":{parsedUrl.Port}" : string.Empty;
            normalized =
                $"{schemePrefix}{hostPrefix}{parsedUrl.DisplayHost}{portSuffix}{parsedUrl.Resource}";
            parsed = new ParsedPattern(
                false,
                scheme,
                parsedUrl.Host,
                wildcardHost,
                explicitPort,
                parsedUrl.Resource);
            failure = string.Empty;
            return true;
        }

        private static bool TryReadExplicitPort(
            string authority,
            out bool hasExplicitPort,
            out string failure)
        {
            hasExplicitPort = false;
            if (authority.StartsWith("[", StringComparison.Ordinal))
            {
                int closingBracket = authority.IndexOf(']');
                if (closingBracket < 0)
                {
                    failure = "Pattern IPv6 host is malformed.";
                    return false;
                }

                if (closingBracket == authority.Length - 1)
                {
                    failure = string.Empty;
                    return true;
                }
                if (authority[closingBracket + 1] != ':' ||
                    closingBracket + 2 >= authority.Length)
                {
                    failure = "Pattern port is malformed.";
                    return false;
                }
                hasExplicitPort = true;
                failure = string.Empty;
                return true;
            }

            int firstColon = authority.IndexOf(':');
            if (firstColon < 0)
            {
                failure = string.Empty;
                return true;
            }
            if (authority.IndexOf(':', firstColon + 1) >= 0)
            {
                failure = "Pattern IPv6 hosts must use brackets.";
                return false;
            }
            if (firstColon == authority.Length - 1)
            {
                failure = "Pattern port is malformed.";
                return false;
            }

            hasExplicitPort = true;
            failure = string.Empty;
            return true;
        }

        private static bool TryValidateText(
            string value,
            string label,
            out string failure)
        {
            for (var index = 0; index < value.Length; index++)
            {
                char character = value[index];
                if (char.IsControl(character))
                {
                    failure = $"{label} contains a control character.";
                    return false;
                }
                if (char.IsWhiteSpace(character))
                {
                    failure = $"{label} contains whitespace.";
                    return false;
                }
                if (character == '\\')
                {
                    failure = $"{label} contains a backslash.";
                    return false;
                }
                if (character != '%')
                    continue;
                if (index + 2 >= value.Length ||
                    !TryHex(value[index + 1], out int high) ||
                    !TryHex(value[index + 2], out int low))
                {
                    failure = $"{label} contains a malformed percent escape.";
                    return false;
                }

                int decoded = (high << 4) | low;
                if (decoded < 0x20 || decoded == 0x7f)
                {
                    failure = $"{label} contains an encoded control character.";
                    return false;
                }
                if (decoded == '\\')
                {
                    failure = $"{label} contains an encoded backslash.";
                    return false;
                }
                index += 2;
            }

            failure = string.Empty;
            return true;
        }

        private static bool TryHex(char value, out int parsed)
        {
            if (value >= '0' && value <= '9')
            {
                parsed = value - '0';
                return true;
            }
            if (value >= 'a' && value <= 'f')
            {
                parsed = value - 'a' + 10;
                return true;
            }
            if (value >= 'A' && value <= 'F')
            {
                parsed = value - 'A' + 10;
                return true;
            }

            parsed = 0;
            return false;
        }

        private static int FindResourceStart(string value, int startIndex)
        {
            for (int index = startIndex; index < value.Length; index++)
            {
                char character = value[index];
                if (character == '/' || character == '?' || character == '#')
                    return index;
            }
            return -1;
        }

        private static bool Matches(ParsedPattern pattern, ParsedUrl url)
        {
            if (pattern.IsFullWildcard)
                return true;
            if (!string.IsNullOrEmpty(pattern.Scheme) &&
                !pattern.Scheme.Equals(url.Scheme, StringComparison.Ordinal))
            {
                return false;
            }
            if (pattern.ExplicitPort >= 0)
            {
                if (pattern.ExplicitPort != url.Port)
                    return false;
            }
            else if (!url.IsDefaultPort)
            {
                return false;
            }

            if (pattern.WildcardHost)
            {
                if (!url.Host.Equals(pattern.Host, StringComparison.Ordinal) &&
                    !url.Host.EndsWith($".{pattern.Host}", StringComparison.Ordinal))
                {
                    return false;
                }
            }
            else if (!url.Host.Equals(pattern.Host, StringComparison.Ordinal))
            {
                return false;
            }

            return GlobMatches(pattern.Resource, url.Resource);
        }

        private static bool GlobMatches(string pattern, string value)
        {
            var patternIndex = 0;
            var valueIndex = 0;
            var wildcardIndex = -1;
            var wildcardValueIndex = 0;

            while (valueIndex < value.Length)
            {
                if (patternIndex < pattern.Length &&
                    pattern[patternIndex] == value[valueIndex])
                {
                    patternIndex++;
                    valueIndex++;
                    continue;
                }
                if (patternIndex < pattern.Length && pattern[patternIndex] == '*')
                {
                    wildcardIndex = patternIndex++;
                    wildcardValueIndex = valueIndex;
                    continue;
                }
                if (wildcardIndex >= 0)
                {
                    patternIndex = wildcardIndex + 1;
                    valueIndex = ++wildcardValueIndex;
                    continue;
                }
                return false;
            }

            while (patternIndex < pattern.Length && pattern[patternIndex] == '*')
                patternIndex++;
            return patternIndex == pattern.Length;
        }

        private readonly struct ParsedUrl
        {
            internal readonly string Scheme;
            internal readonly string Host;
            internal readonly string DisplayHost;
            internal readonly int Port;
            internal readonly bool IsDefaultPort;
            internal readonly UriHostNameType HostNameType;
            internal readonly string Resource;
            internal readonly string Normalized;

            internal ParsedUrl(
                string scheme,
                string host,
                string displayHost,
                int port,
                bool isDefaultPort,
                UriHostNameType hostNameType,
                string resource,
                string normalized)
            {
                Scheme = scheme;
                Host = host;
                DisplayHost = displayHost;
                Port = port;
                IsDefaultPort = isDefaultPort;
                HostNameType = hostNameType;
                Resource = resource;
                Normalized = normalized;
            }
        }

        private readonly struct ParsedPattern
        {
            internal static readonly ParsedPattern FullWildcard =
                new ParsedPattern(true, string.Empty, string.Empty, false, -1, string.Empty);

            internal readonly bool IsFullWildcard;
            internal readonly string Scheme;
            internal readonly string Host;
            internal readonly bool WildcardHost;
            internal readonly int ExplicitPort;
            internal readonly string Resource;

            internal ParsedPattern(
                bool isFullWildcard,
                string scheme,
                string host,
                bool wildcardHost,
                int explicitPort,
                string resource)
            {
                IsFullWildcard = isFullWildcard;
                Scheme = scheme;
                Host = host;
                WildcardHost = wildcardHost;
                ExplicitPort = explicitPort;
                Resource = resource;
            }
        }
    }
}
