using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BabyCheese.Lottie.Editor
{
    internal readonly struct LottieCapabilityResult
    {
        internal RenderPath RenderPath { get; }
        internal LottieFeature Features { get; }
        internal string Summary { get; }

        internal LottieCapabilityResult(
            RenderPath renderPath,
            LottieFeature features,
            string summary)
        {
            RenderPath = renderPath;
            Features = features;
            Summary = summary;
        }
    }

    internal static class LottieCapabilityAnalysis
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        internal static LottieCapabilityResult AnalyzeJson(byte[] jsonUtf8)
        {
            if (jsonUtf8 == null || jsonUtf8.Length == 0)
                throw new FormatException("Lottie capability input is empty.");

            string json;
            try
            {
                json = StrictUtf8.GetString(jsonUtf8);
            }
            catch (DecoderFallbackException exception)
            {
                throw new FormatException("Lottie capability input is not valid UTF-8.", exception);
            }

            JToken root;
            try
            {
                root = JToken.Parse(json);
            }
            catch (JsonReaderException exception)
            {
                throw new FormatException(
                    $"Lottie capability input is malformed JSON: {exception.Message}", exception);
            }

            return Analyze(root);
        }

        internal static LottieCapabilityResult Analyze(JToken root)
        {
            if (root == null)
                throw new ArgumentNullException(nameof(root));

            LottieFeature features = LottieFeature.None;
            var pending = new Stack<JToken>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                JToken token = pending.Pop();
                JObject item = token as JObject;
                if (item != null)
                {
                    DetectItemFeatures(item, ref features);
                    foreach (JProperty property in item.Properties())
                        pending.Push(property.Value);
                    continue;
                }

                JArray array = token as JArray;
                if (array == null)
                    continue;
                foreach (JToken child in array)
                    pending.Push(child);
            }

            RenderPath renderPath = features == LottieFeature.None
                ? RenderPath.Mesh
                : RenderPath.Native;
            return new LottieCapabilityResult(renderPath, features, BuildSummary(features));
        }

        private static void DetectItemFeatures(JObject item, ref LottieFeature features)
        {
            if (HasContent(item["masksProperties"]))
                features |= LottieFeature.Masks;
            if (IsNonZero(item["tt"]) || IsNonZero(item["td"]))
                features |= LottieFeature.TrackMattes;
            if (item["ty"]?.Type == JTokenType.String && item["ty"].Value<string>() == "mm")
                features |= LottieFeature.MergePaths;
            if (IsNonZero(item["bm"]))
                features |= LottieFeature.BlendModes;
            if (HasContent(item["ef"]))
                features |= LottieFeature.Effects;

            JToken type = item["ty"];
            if (type?.Type == JTokenType.Integer)
            {
                int layerType = type.Value<int>();
                if (layerType == 5)
                    features |= LottieFeature.Text;
                else if (layerType == 2)
                    features |= LottieFeature.Images;
            }

            JToken expression = item["x"];
            if (expression?.Type == JTokenType.String &&
                !string.IsNullOrWhiteSpace(expression.Value<string>()))
            {
                features |= LottieFeature.Expressions;
            }
        }

        private static bool HasContent(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null || token.Type == JTokenType.Undefined)
                return false;
            JArray array = token as JArray;
            return array == null || array.Count > 0;
        }

        private static bool IsNonZero(JToken token)
        {
            if (token == null)
                return false;
            if (token.Type == JTokenType.Boolean)
                return token.Value<bool>();
            if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float)
                return false;
            return token.Value<double>() != 0d;
        }

        private static string BuildSummary(LottieFeature features)
        {
            if (features == LottieFeature.None)
                return "Mesh: no parity-lane features detected.";

            var summary = new StringBuilder("Native: ");
            bool hasPrevious = false;
            AppendFeature(summary, features, LottieFeature.Masks, "masks", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.TrackMattes, "track mattes", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.MergePaths, "merge paths", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.BlendModes, "blend modes", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.Effects, "effects", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.Text, "text", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.Images, "images", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.Expressions, "expressions", ref hasPrevious);
            summary.Append('.');
            return summary.ToString();
        }

        private static void AppendFeature(
            StringBuilder summary,
            LottieFeature detected,
            LottieFeature feature,
            string label,
            ref bool hasPrevious)
        {
            if ((detected & feature) == 0)
                return;
            if (hasPrevious)
                summary.Append(", ");
            summary.Append(label);
            hasPrevious = true;
        }
    }
}
