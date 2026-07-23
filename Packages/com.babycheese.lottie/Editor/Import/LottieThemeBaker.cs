using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BabyCheese.Lottie.Editor
{
    internal readonly struct LottieThemeBakeVariant
    {
        internal string Id { get; }

        internal LottieThemeBakeVariant(string id)
        {
            Id = id;
        }
    }

    internal readonly struct LottieThemeBakeResult
    {
        private readonly LottieThemeBakeVariant[] variants;

        internal JObject DefaultRoot { get; }
        internal IReadOnlyList<LottieThemeBakeVariant> Variants =>
            variants ?? Array.Empty<LottieThemeBakeVariant>();

        internal LottieThemeBakeResult(
            JObject defaultRoot,
            LottieThemeBakeVariant[] variants)
        {
            DefaultRoot = defaultRoot;
            this.variants = variants ?? Array.Empty<LottieThemeBakeVariant>();
        }
    }

    /// <summary>
    /// Applies dotLottie v2 theme rules to owned Lottie trees before the regular importer pipeline.
    /// Slot resolution remains an explicit later step so the native lane can retain slot metadata.
    /// </summary>
    internal static class LottieThemeBaker
    {
        private const int MaximumSlotResolutionDepth = 64;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        internal static LottieThemeBakeResult Bake(
            LottieContainerAnimation animation,
            JObject sourceRoot,
            LottieContainerContent container)
        {
            if (sourceRoot == null)
                throw new ArgumentNullException(nameof(sourceRoot));
            if (container == null)
                throw new ArgumentNullException(nameof(container));

            JObject defaultRoot = (JObject)sourceRoot.DeepClone();
            if (animation.ThemeIds.Count == 0)
            {
                return new LottieThemeBakeResult(
                    defaultRoot,
                    Array.Empty<LottieThemeBakeVariant>());
            }

            var variants = new LottieThemeBakeVariant[animation.ThemeIds.Count];
            for (var themeIndex = 0; themeIndex < animation.ThemeIds.Count; themeIndex++)
            {
                string themeId = animation.ThemeIds[themeIndex];
                LottieContainerResource theme = FindTheme(container.Themes, themeId);
                FindTheme(container.Themes, themeId);
                variants[themeIndex] = new LottieThemeBakeVariant(themeId);
            }

            return new LottieThemeBakeResult(defaultRoot, variants);
        }

        internal static JObject BakeVariant(
            LottieContainerAnimation animation,
            JObject sourceRoot,
            LottieContainerContent container,
            string themeId)
        {
            if (sourceRoot == null)
                throw new ArgumentNullException(nameof(sourceRoot));
            if (container == null)
                throw new ArgumentNullException(nameof(container));

            LottieContainerResource theme = FindTheme(container.Themes, themeId);
            JObject themedRoot = (JObject)sourceRoot.DeepClone();
            ApplyTheme(animation.Id, themeId, theme.Bytes, themedRoot);
            return themedRoot;
        }

        internal static JObject ResolveSlots(JObject root)
        {
            if (root == null)
                throw new ArgumentNullException(nameof(root));
            if (root["slots"] is not JObject slots || slots.Count == 0)
                return root;

            var activeSlots = new HashSet<string>(StringComparer.Ordinal);
            foreach (JProperty property in root.Properties())
            {
                if (string.Equals(property.Name, "slots", StringComparison.Ordinal))
                    continue;
                ResolveToken(property.Value, slots, activeSlots, 0);
            }
            root.Remove("slots");
            return root;
        }

        private static LottieContainerResource FindTheme(
            IReadOnlyList<LottieContainerResource> themes,
            string id)
        {
            for (var index = 0; index < themes.Count; index++)
            {
                if (string.Equals(themes[index].Id, id, StringComparison.Ordinal))
                    return themes[index];
            }
            throw new FormatException($"dotLottie theme '{id}' has no retained resource data.");
        }

        private static void ApplyTheme(
            string animationId,
            string themeId,
            byte[] themeUtf8,
            JObject root)
        {
            JObject theme;
            try
            {
                theme = JObject.Parse(StrictUtf8.GetString(themeUtf8));
            }
            catch (Exception exception) when (
                exception is DecoderFallbackException ||
                exception is JsonException)
            {
                throw new FormatException(
                    $"dotLottie theme '{themeId}' is not valid UTF-8 JSON: {exception.Message}",
                    exception);
            }

            if (theme["rules"] is not JArray rules)
                throw new FormatException($"dotLottie theme '{themeId}' requires a 'rules' array.");
            if (root["slots"] is not JObject slots)
            {
                if (rules.Count == 0)
                    return;
                throw new FormatException(
                    $"dotLottie theme '{themeId}' contains rules, but animation '{animationId}' has no Lottie slots.");
            }

            var seenRuleIds = new HashSet<string>(StringComparer.Ordinal);
            for (var ruleIndex = 0; ruleIndex < rules.Count; ruleIndex++)
            {
                if (rules[ruleIndex] is not JObject rule)
                {
                    throw new FormatException(
                        $"dotLottie theme '{themeId}' rule {ruleIndex} must be an object.");
                }
                if (!AppliesToAnimation(rule, animationId, themeId, ruleIndex))
                    continue;

                string id = rule.Value<string>("id");
                string type = rule.Value<string>("type");
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(type))
                {
                    throw new FormatException(
                        $"dotLottie theme '{themeId}' rule {ruleIndex} requires non-empty 'id' and 'type' strings.");
                }
                if (!seenRuleIds.Add(id))
                {
                    throw new FormatException(
                        $"dotLottie theme '{themeId}' contains duplicate applicable rule id '{id}'.");
                }
                if (slots[id] is not JObject slot || slot["p"] == null)
                {
                    throw new FormatException(
                        $"dotLottie theme '{themeId}' rule '{id}' targets an unknown or malformed Lottie slot.");
                }

                slot["p"] = BuildSlotProperty(themeId, ruleIndex, type, rule);
            }
        }

        private static bool AppliesToAnimation(
            JObject rule,
            string animationId,
            string themeId,
            int ruleIndex)
        {
            JToken animationsToken = rule["animations"];
            if (animationsToken == null || animationsToken.Type == JTokenType.Null)
                return true;
            if (animationsToken is not JArray animations)
            {
                throw new FormatException(
                    $"dotLottie theme '{themeId}' rule {ruleIndex} property 'animations' must be an array.");
            }

            var found = false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < animations.Count; index++)
            {
                if (animations[index].Type != JTokenType.String ||
                    string.IsNullOrWhiteSpace(animations[index].Value<string>()))
                {
                    throw new FormatException(
                        $"dotLottie theme '{themeId}' rule {ruleIndex} animation at index {index} must be a non-empty string.");
                }
                string candidate = animations[index].Value<string>();
                if (!seen.Add(candidate))
                {
                    throw new FormatException(
                        $"dotLottie theme '{themeId}' rule {ruleIndex} contains duplicate animation id '{candidate}'.");
                }
                found |= string.Equals(candidate, animationId, StringComparison.Ordinal);
            }
            return found;
        }

        private static JToken BuildSlotProperty(
            string themeId,
            int ruleIndex,
            string type,
            JObject rule)
        {
            bool hasExpression = rule["expression"]?.Type == JTokenType.String &&
                                 !string.IsNullOrWhiteSpace(rule.Value<string>("expression"));
            bool hasValue = rule["value"] != null && rule["value"].Type != JTokenType.Null;
            bool hasKeyframes = rule["keyframes"] != null && rule["keyframes"].Type != JTokenType.Null;
            if (!hasExpression && hasValue == hasKeyframes)
            {
                throw new FormatException(
                    $"dotLottie theme '{themeId}' rule {ruleIndex} requires exactly one of 'value' or 'keyframes'.");
            }

            if (string.Equals(type, "Image", StringComparison.Ordinal))
            {
                if (hasExpression || hasKeyframes || rule["value"] is not JObject image)
                {
                    throw new FormatException(
                        $"dotLottie theme '{themeId}' Image rule {ruleIndex} requires a static object 'value'.");
                }
                return image.DeepClone();
            }

            if (string.Equals(type, "Text", StringComparison.Ordinal))
                return BuildTextProperty(themeId, ruleIndex, rule, hasExpression, hasValue);
            if (!IsNumericRuleType(type))
            {
                throw new FormatException(
                    $"dotLottie theme '{themeId}' rule {ruleIndex} has unsupported type '{type}'.");
            }

            var property = hasValue
                ? new JObject
                {
                    ["a"] = 0,
                    ["k"] = rule["value"].DeepClone()
                }
                : BuildAnimatedNumericProperty(themeId, ruleIndex, (JArray)rule["keyframes"]);
            if (hasExpression)
                property["x"] = rule.Value<string>("expression");
            return property;
        }

        private static JObject BuildTextProperty(
            string themeId,
            int ruleIndex,
            JObject rule,
            bool hasExpression,
            bool hasValue)
        {
            var keyframes = new JArray();
            if (hasValue)
            {
                if (rule["value"] is not JObject textValue)
                {
                    throw new FormatException(
                        $"dotLottie theme '{themeId}' Text rule {ruleIndex} value must be an object.");
                }
                keyframes.Add(new JObject { ["t"] = 0, ["s"] = textValue.DeepClone() });
            }
            else if (rule["keyframes"] is JArray sourceKeyframes)
            {
                CopyThemeKeyframes(themeId, ruleIndex, sourceKeyframes, keyframes, true);
            }
            else if (!hasExpression)
            {
                throw new FormatException(
                    $"dotLottie theme '{themeId}' Text rule {ruleIndex} requires text keyframes.");
            }

            var property = new JObject { ["k"] = keyframes };
            if (hasExpression)
                property["x"] = rule.Value<string>("expression");
            return property;
        }

        private static JObject BuildAnimatedNumericProperty(
            string themeId,
            int ruleIndex,
            JArray sourceKeyframes)
        {
            var keyframes = new JArray();
            CopyThemeKeyframes(themeId, ruleIndex, sourceKeyframes, keyframes, false);
            return new JObject { ["a"] = 1, ["k"] = keyframes };
        }

        private static void CopyThemeKeyframes(
            string themeId,
            int ruleIndex,
            JArray source,
            JArray destination,
            bool requireObjectValue)
        {
            if (source.Count == 0)
            {
                throw new FormatException(
                    $"dotLottie theme '{themeId}' rule {ruleIndex} keyframes must not be empty.");
            }
            double previousFrame = double.NegativeInfinity;
            for (var index = 0; index < source.Count; index++)
            {
                if (source[index] is not JObject sourceKeyframe ||
                    sourceKeyframe["frame"]?.Type is not (JTokenType.Integer or JTokenType.Float) ||
                    sourceKeyframe["value"] == null ||
                    sourceKeyframe["value"].Type == JTokenType.Null)
                {
                    throw new FormatException(
                        $"dotLottie theme '{themeId}' rule {ruleIndex} keyframe {index} requires numeric 'frame' and a 'value'.");
                }
                double frame = sourceKeyframe.Value<double>("frame");
                if (double.IsNaN(frame) || double.IsInfinity(frame) || frame <= previousFrame)
                {
                    throw new FormatException(
                        $"dotLottie theme '{themeId}' rule {ruleIndex} keyframe frames must be finite and strictly increasing.");
                }
                if (requireObjectValue && sourceKeyframe["value"] is not JObject)
                {
                    throw new FormatException(
                        $"dotLottie theme '{themeId}' Text rule {ruleIndex} keyframe {index} value must be an object.");
                }

                var target = new JObject
                {
                    ["t"] = frame,
                    ["s"] = sourceKeyframe["value"].DeepClone()
                };
                CopyOptionalKeyframeMember(sourceKeyframe, target, "i");
                CopyOptionalKeyframeMember(sourceKeyframe, target, "o");
                CopyOptionalKeyframeMember(sourceKeyframe, target, "h");
                CopyOptionalKeyframeMember(sourceKeyframe, target, "to");
                CopyOptionalKeyframeMember(sourceKeyframe, target, "ti");
                destination.Add(target);
                previousFrame = frame;
            }
        }

        private static void CopyOptionalKeyframeMember(JObject source, JObject target, string name)
        {
            if (source[name] != null)
                target[name] = source[name].DeepClone();
        }

        private static bool IsNumericRuleType(string type)
        {
            return string.Equals(type, "Color", StringComparison.Ordinal) ||
                   string.Equals(type, "Scalar", StringComparison.Ordinal) ||
                   string.Equals(type, "Position", StringComparison.Ordinal) ||
                   string.Equals(type, "Vector", StringComparison.Ordinal) ||
                   string.Equals(type, "Gradient", StringComparison.Ordinal);
        }

        private static void ResolveToken(
            JToken token,
            JObject slots,
            HashSet<string> activeSlots,
            int depth)
        {
            if (depth > MaximumSlotResolutionDepth)
                throw new FormatException("Lottie slot nesting exceeds the supported safety limit.");

            if (token is JObject value)
            {
                string slotId = value.Value<string>("sid");
                if (!string.IsNullOrEmpty(slotId))
                {
                    if (slots[slotId] is not JObject slot || slot["p"] == null)
                        throw new FormatException($"Lottie property references unknown slot '{slotId}'.");
                    if (!activeSlots.Add(slotId))
                        throw new FormatException($"Lottie slot '{slotId}' contains a cyclic slot reference.");

                    JToken replacement = slot["p"].DeepClone();
                    if (replacement is not JObject replacementObject)
                    {
                        throw new FormatException(
                            $"Lottie slot '{slotId}' property 'p' must be an object for object property replacement.");
                    }
                    value.Remove("sid");
                    foreach (JProperty replacementProperty in replacementObject.Properties())
                        value[replacementProperty.Name] = replacementProperty.Value.DeepClone();
                    ResolveToken(value, slots, activeSlots, depth + 1);
                    activeSlots.Remove(slotId);
                    return;
                }

                foreach (JProperty property in value.Properties())
                    ResolveToken(property.Value, slots, activeSlots, depth + 1);
                return;
            }

            if (token is not JArray array)
                return;
            for (var index = 0; index < array.Count; index++)
                ResolveToken(array[index], slots, activeSlots, depth + 1);
        }
    }
}
