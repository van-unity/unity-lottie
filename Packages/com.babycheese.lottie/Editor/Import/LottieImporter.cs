using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BabyCheese.Lottie;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    [ScriptedImporter(10, new[] { "tgs", "lottie" }, new[] { "json" })]
    internal sealed class LottieImporter : ScriptedImporter
    {
        [SerializeField, Tooltip(
            "Optional deterministic font mappings and dynamic-text declarations used while importing text layers.")]
        private LottieFontMapAsset fontMap;

        public override void OnImportAsset(AssetImportContext context)
        {
            if (fontMap != null)
            {
                string fontMapPath = AssetDatabase.GetAssetPath(fontMap);
                if (!string.IsNullOrEmpty(fontMapPath))
                {
                    context.DependsOnSourceAsset(fontMapPath);
                    string[] dependencies = AssetDatabase.GetDependencies(fontMapPath, false);
                    for (var index = 0; index < dependencies.Length; index++)
                        context.DependsOnSourceAsset(dependencies[index]);
                }
            }
            var sourceBytes = File.ReadAllBytes(context.assetPath);
            var extension = Path.GetExtension(context.assetPath);
            LottieContainerContent container;
            try
            {
                container = LottieContainer.Read(extension, sourceBytes);
            }
            catch (FormatException exception)
            {
                if (string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase) &&
                    !LottieContainer.LooksLikeLottieJson(sourceBytes))
                {
                    ImportUnrelatedJson(context, sourceBytes);
                    return;
                }

                ImportInvalidLottie(context, exception.Message);
                return;
            }

            var imported = new Dictionary<string, LottieAsset>(StringComparer.Ordinal);
            var importedInOrder = new List<LottieAsset>(container.Animations.Count);
            try
            {
                for (var animationIndex = 0;
                     animationIndex < container.Animations.Count;
                     animationIndex++)
                {
                    var animation = container.Animations[animationIndex];
                    var runtimeJson = container.Images.Count == 0
                        ? animation.JsonUtf8
                        : LottieNativeJsonResourceResolver.Resolve(
                            animation.Id,
                            animation.JsonUtf8,
                            container);
                    var sourceRoot = JObject.Parse(Encoding.UTF8.GetString(runtimeJson));
                    LottieThemeBakeResult themeBake = LottieThemeBaker.Bake(
                        animation,
                        sourceRoot,
                        container);
                    var importedBindings = new List<LottieBinding>();
                    JObject nativeRoot = BakeExpressionsAndBindings(
                        animation.Id,
                        themeBake.DefaultRoot,
                        importedBindings,
                        out JObject root,
                        out string expressionDiagnostic);
                    RejectUnsupportedRuntimeBindings(
                        animation.Id,
                        string.Empty,
                        importedBindings,
                        0);
                    LottieTextBakeResult textBake = BakeStaticText(
                        animation.Id,
                        string.Empty,
                        nativeRoot,
                        container.Fonts,
                        fontMap);
                    byte[] propertyIr = LottiePropertyIrWriter.Write(root);
                    if (!LottiePropertyIr.TryReadHeader(propertyIr, out _, out string propertyError))
                    {
                        throw new FormatException(
                            $"Animation '{animation.Id}' property IR is invalid: {propertyError}");
                    }
                    var capability = LottieCapabilityAnalysis.Analyze(root);
                    var animationName = root.Value<string>("nm") ?? animation.Id;
                    var frames = LottieMeshBaker.Bake(
                        root,
                        out var bakeDiagnostic,
                        out var handledParityFeatures);
                    var bakedIr = LottieBakedIrWriter.Write(frames);
                    LottieTheme[] themes = BakeThemes(
                        animation.Id,
                        themeBake.Variants,
                        importedBindings,
                        propertyIr,
                        container.Fonts,
                        fontMap,
                        out string themeDiagnostic);
                    capability = RouteRuntimeBindingsToNative(
                        capability,
                        importedBindings.Count);
                    var markers = ReadMarkers(root);
                    var featureReport = BuildFeatureReport(root, capability);
                    var diagnostic = BuildDiagnostic(
                        capability,
                        bakeDiagnostic,
                        handledParityFeatures);
                    diagnostic = AppendDiagnostic(diagnostic, themeDiagnostic);
                    diagnostic = AppendDiagnostic(diagnostic, expressionDiagnostic);
                    if (importedBindings.Count > 0)
                    {
                        diagnostic = AppendDiagnostic(
                            diagnostic,
                            $"Runtime bindings: Auto routes {importedBindings.Count} imported slot" +
                            $"{(importedBindings.Count == 1 ? string.Empty : "s")} to Native; " +
                            "explicit Managed supports only proven static-geometry transform, opacity, " +
                            "and single-solid-color channels.");
                    }
                    diagnostic = AppendDiagnostic(
                        diagnostic,
                        BuildTextDiagnostic(textBake.Plan));
                    byte[] importedRuntimeJson = SerializeJson(textBake.RenderRoot);

                    var asset = ScriptableObject.CreateInstance<LottieAsset>();
                    asset.name = animationName;
                    asset.SetImportedData(
                        animation.Id,
                        animationName,
                        root.Value<string>("v"),
                        root.Value<int>("w"),
                        root.Value<int>("h"),
                        root.Value<float>("fr"),
                        root.Value<float>("ip"),
                        root.Value<float>("op"),
                        capability.RenderPath,
                        capability.Features,
                        featureReport,
                        diagnostic,
                        bakedIr,
                        importedRuntimeJson,
                        markers,
                        BuildLayerRoutes(capability),
                        animation.InitialThemeId,
                        themes,
                        importedBindings.ToArray(),
                        propertyIr,
                        textBake.Plan);

                    imported.Add(animation.Id, asset);
                    importedInOrder.Add(asset);
                }
            }
            catch (Exception exception) when (
                exception is FormatException ||
                exception is Newtonsoft.Json.JsonException ||
                exception is ArgumentException ||
                exception is InvalidOperationException ||
                exception is OverflowException)
            {
                DestroyTransientAssets(importedInOrder);
                ImportInvalidLottie(context, exception.Message);
                return;
            }

            if (!imported.TryGetValue(container.DefaultAnimationId, out var mainAsset))
            {
                DestroyTransientAssets(importedInOrder);
                ImportInvalidLottie(
                    context,
                    $"Container default animation '{container.DefaultAnimationId}' was not imported.");
                return;
            }

            for (var animationIndex = 0; animationIndex < container.Animations.Count; animationIndex++)
            {
                var animation = container.Animations[animationIndex];
                var asset = importedInOrder[animationIndex];
                context.AddObjectToAsset($"animation-{animationIndex:000}-{animation.Id}", asset);
                Debug.Log(
                    $"Lottie import '{context.assetPath}' [{animation.Id}]: {asset.FeatureReport}" +
                    (string.IsNullOrEmpty(asset.ImportDiagnostic)
                        ? string.Empty
                        : $" {asset.ImportDiagnostic}"),
                    asset);
            }
            context.SetMainObject(mainAsset);
        }

        private static void DestroyTransientAssets(List<LottieAsset> assets)
        {
            for (var index = 0; index < assets.Count; index++)
            {
                if (assets[index] != null)
                    UnityEngine.Object.DestroyImmediate(assets[index]);
            }
        }

        private static void ImportUnrelatedJson(AssetImportContext context, byte[] sourceBytes)
        {
            var text = new TextAsset(Encoding.UTF8.GetString(sourceBytes))
            {
                name = Path.GetFileNameWithoutExtension(context.assetPath)
            };
            context.AddObjectToAsset("text", text);
            context.SetMainObject(text);
        }

        private static void ImportInvalidLottie(AssetImportContext context, string diagnostic)
        {
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.name = Path.GetFileNameWithoutExtension(context.assetPath);
            asset.SetImportedData(
                "invalid",
                asset.name,
                string.Empty,
                0,
                0,
                0f,
                0f,
                0f,
                RenderPath.Mesh,
                LottieFeature.None,
                string.Empty,
                diagnostic,
                Array.Empty<byte>(),
                Array.Empty<byte>(),
                Array.Empty<LottieMarker>());
            context.AddObjectToAsset("invalid-lottie", asset);
            context.SetMainObject(asset);
            context.LogImportError(diagnostic);
        }

        private static LottieMarker[] ReadMarkers(JObject root)
        {
            if (root["markers"] is not JArray markerTokens || markerTokens.Count == 0)
                return Array.Empty<LottieMarker>();
            var frameRate = root.Value<float>("fr");
            var inFrame = root.Value<float>("ip");
            var markers = new LottieMarker[markerTokens.Count];
            for (var i = 0; i < markerTokens.Count; i++)
            {
                var marker = markerTokens[i] as JObject;
                var name = marker?.Value<string>("cm") ?? $"Marker {i + 1}";
                var time = ((marker?.Value<float?>("tm") ?? inFrame) - inFrame) / frameRate;
                var duration = (marker?.Value<float?>("dr") ?? 0f) / frameRate;
                markers[i] = new LottieMarker(name, time, duration);
            }
            return markers;
        }

        private static LottieLayerRouteInfo[] BuildLayerRoutes(LottieCapabilityResult capability)
        {
            var routes = capability.LayerRoutes;
            var result = new LottieLayerRouteInfo[routes.Length];
            for (var index = 0; index < routes.Length; index++)
            {
                var route = routes[index];
                result[index] = new LottieLayerRouteInfo(
                    route.CompositionSlot,
                    route.SourceArraySlot,
                    route.LayerName,
                    route.LayerIndex,
                    route.RenderPath,
                    route.Features);
            }
            return result;
        }

        private static LottieTheme[] BakeThemes(
            string animationId,
            IReadOnlyList<LottieThemeBakeVariant> variants,
            List<LottieBinding> importedBindings,
            byte[] baselinePropertyIr,
            IReadOnlyList<LottieContainerResource> embeddedFonts,
            LottieFontMapAsset fontMap,
            out string diagnostic)
        {
            if (variants.Count == 0)
            {
                diagnostic = string.Empty;
                return Array.Empty<LottieTheme>();
            }

            var themes = new LottieTheme[variants.Count];
            var diagnostics = new StringBuilder();
            for (var index = 0; index < variants.Count; index++)
            {
                LottieThemeBakeVariant variant = variants[index];
                int firstVariantBinding = importedBindings.Count;
                JObject nativeRoot = BakeExpressionsAndBindings(
                    animationId,
                    variant.Root,
                    importedBindings,
                    out JObject managedRoot,
                    out string expressionDiagnostic);
                RejectUnsupportedRuntimeBindings(
                    animationId,
                    variant.Id,
                    importedBindings,
                    firstVariantBinding);
                LottieTextBakeResult textBake = BakeStaticText(
                    animationId,
                    variant.Id,
                    nativeRoot,
                    embeddedFonts,
                    fontMap);
                byte[] propertyIr = LottiePropertyIrWriter.Write(managedRoot);
                if (!LottiePropertyIr.TryReadHeader(propertyIr, out _, out string propertyError))
                {
                    throw new FormatException(
                        $"Theme '{variant.Id}' property IR is invalid: {propertyError}");
                }
                if (!LottiePropertyIr.ArePropertySchemasCompatible(
                        baselinePropertyIr,
                        propertyIr,
                        out string schemaError))
                {
                    throw new FormatException(
                        $"Theme '{variant.Id}' property schema is incompatible: {schemaError}");
                }
                var frames = LottieMeshBaker.Bake(
                    managedRoot,
                    out string bakeDiagnostic,
                    out _);
                themes[index] = new LottieTheme(
                    variant.Id,
                    LottieBakedIrWriter.Write(frames),
                    SerializeJson(textBake.RenderRoot),
                    propertyIr,
                    textBake.Plan);
                string variantDiagnostic = AppendDiagnostic(
                    bakeDiagnostic,
                    expressionDiagnostic);
                variantDiagnostic = AppendDiagnostic(
                    variantDiagnostic,
                    BuildTextDiagnostic(textBake.Plan));
                if (!string.IsNullOrEmpty(variantDiagnostic))
                {
                    if (diagnostics.Length > 0)
                        diagnostics.Append(' ');
                    diagnostics.Append("Theme '").Append(variant.Id).Append("': ")
                        .Append(variantDiagnostic);
                }
            }
            diagnostic = diagnostics.ToString();
            return themes;
        }

        private static JObject BakeExpressionsAndBindings(
            string animationId,
            JObject sourceRoot,
            List<LottieBinding> importedBindings,
            out JObject managedRoot,
            out string diagnostic)
        {
            var metadata = new LottieExpressionCompositionMetadata(
                animationId,
                sourceRoot.Value<double>("fr"),
                sourceRoot.Value<double>("ip"),
                sourceRoot.Value<double>("op"));
            LottieExpressionBakeResult result = LottieExpressionBaker.Bake(
                sourceRoot,
                metadata);
            JObject nativeRoot = result.Composition;
            AddBindings(nativeRoot, result.Bindings, result.Diagnostics, importedBindings);
            managedRoot = LottieThemeBaker.ResolveSlots((JObject)nativeRoot.DeepClone());
            diagnostic = BuildExpressionDiagnostic(result);
            return nativeRoot;
        }

        private static LottieTextBakeResult BakeStaticText(
            string animationId,
            string themeId,
            JObject nativeRoot,
            IReadOnlyList<LottieContainerResource> embeddedFonts,
            LottieFontMapAsset fontMap)
        {
            LottieTextBakeResult result = LottieTextPlanBaker.Bake(
                animationId,
                nativeRoot,
                embeddedFonts,
                fontMap);
            string context = string.IsNullOrEmpty(themeId)
                ? $"Animation '{animationId}'"
                : $"Animation '{animationId}' theme '{themeId}'";
            string planDiagnostic = BuildTextDiagnostic(result.Plan);
            if (!result.Plan.IsComplete)
            {
                throw new FormatException(
                    $"{context} text shaping did not complete. {planDiagnostic}");
            }

            ReadOnlySpan<LottieTextLayerPlan> layers = result.Plan.Layers;
            for (var index = 0; index < layers.Length; index++)
            {
                LottieTextLayerPlan layer = layers[index];
                if (!layer.SupportsDynamicText)
                    continue;
                throw new FormatException(
                    $"{context} text layer '{layer.LayerName}' is configured as dynamic under " +
                    $"key '{layer.DynamicTextKey}', but the dedicated HarfBuzz runtime text " +
                    "compositor is not available. Remove this layer from the Lottie Font Map's " +
                    "dynamic text entries (or disable Mark All Text Dynamic) and reimport a " +
                    "static value.");
            }
            if (result.RequiresDedicatedRuntimeText)
            {
                throw new FormatException(
                    $"{context} contains static text that could not be converted into safe " +
                    "ThorVG local glyphs, and the dedicated HarfBuzz runtime text compositor " +
                    $"is not available. Simplify or split the text layer and reimport. {planDiagnostic}");
            }
            return result;
        }

        private static void RejectUnsupportedRuntimeBindings(
            string animationId,
            string themeId,
            List<LottieBinding> bindings,
            int firstBinding)
        {
            for (var index = firstBinding; index < bindings.Count; index++)
            {
                LottieBinding binding = bindings[index];
                string context = string.IsNullOrEmpty(themeId)
                    ? $"Animation '{animationId}'"
                    : $"Animation '{animationId}' theme '{themeId}'";
                if (binding.ValueKind == LottieBindingValueKind.Text)
                {
                    throw new FormatException(
                        $"{context} contains runtime text binding '{binding.Id}' at " +
                        $"'{binding.PropertyPath}', but the dedicated HarfBuzz runtime text " +
                        "compositor is not available. Resolve the expression to static text before import.");
                }
                if (binding.ValueKind == LottieBindingValueKind.Json)
                {
                    throw new FormatException(
                        $"{context} contains runtime JSON binding '{binding.Id}' at " +
                        $"'{binding.PropertyPath}', but this package has no validated raw-JSON binding API. " +
                        "Rewrite the expression to return a number, vector, color, or boolean value.");
                }
            }
        }

        private static LottieCapabilityResult RouteRuntimeBindingsToNative(
            in LottieCapabilityResult capability,
            int bindingCount)
        {
            if (bindingCount <= 0)
                return capability;
            ReadOnlySpan<LottieLayerRoute> sourceRoutes = capability.LayerRoutes;
            var routes = new LottieLayerRoute[sourceRoutes.Length];
            for (var index = 0; index < routes.Length; index++)
            {
                LottieLayerRoute route = sourceRoutes[index];
                routes[index] = new LottieLayerRoute(
                    route.CompositionSlot,
                    route.SourceArraySlot,
                    route.LayerName,
                    route.LayerIndex,
                    RenderPath.Native,
                    route.Features);
            }
            string slotLabel = bindingCount == 1 ? "slot" : "slots";
            string verb = bindingCount == 1 ? "requires" : "require";
            string summary = capability.Features == LottieFeature.None
                ? $"Native: {bindingCount} imported runtime binding {slotLabel} {verb} native slot application."
                : capability.Summary +
                  $" Runtime bindings: {bindingCount} imported {slotLabel} {verb} native slot application.";
            return new LottieCapabilityResult(
                RenderPath.Native,
                capability.Features,
                summary,
                routes);
        }

        private static string BuildTextDiagnostic(LottieTextPlan plan)
        {
            if (plan == null || plan.Diagnostics.Length == 0)
                return string.Empty;
            var result = new StringBuilder("Text:");
            ReadOnlySpan<string> diagnostics = plan.Diagnostics;
            for (var index = 0; index < diagnostics.Length; index++)
                result.Append(' ').Append(diagnostics[index]);
            return result.ToString();
        }

        private static void AddBindings(
            JObject root,
            ReadOnlySpan<LottieExpressionBinding> expressions,
            ReadOnlySpan<LottieExpressionDiagnostic> diagnostics,
            List<LottieBinding> destination)
        {
            if (expressions.Length == 0)
                return;
            JObject slots = root["slots"] as JObject;
            if (slots == null)
            {
                slots = new JObject();
                root["slots"] = slots;
            }

            for (var index = 0; index < expressions.Length; index++)
            {
                LottieExpressionBinding expression = expressions[index];
                JObject property = ResolveObjectPointer(root, expression.PropertyPath);
                string slotId = property.Value<string>("sid");
                if (string.IsNullOrEmpty(slotId))
                    slotId = "bc_expr_" + StableBindingHash(expression.Id).ToString("x16");

                var fallbackProperty = (JObject)property.DeepClone();
                fallbackProperty.Remove("sid");
                fallbackProperty.Remove("x");
                slots[slotId] = new JObject { ["p"] = fallbackProperty };
                property["sid"] = slotId;

                if (ContainsBinding(destination, expression.Id))
                    continue;
                destination.Add(ConvertBinding(
                    expression,
                    slotId,
                    FindExpressionDiagnostic(diagnostics, expression.PropertyPath)));
            }
        }

        private static LottieBinding ConvertBinding(
            in LottieExpressionBinding expression,
            string slotId,
            string diagnostic)
        {
            LottieBindingValueKind kind = expression.Fallback.Kind switch
            {
                LottieExpressionValueKind.Number => LottieBindingValueKind.Number,
                LottieExpressionValueKind.Vector2 => LottieBindingValueKind.Vector2,
                LottieExpressionValueKind.Vector3 => LottieBindingValueKind.Vector3,
                LottieExpressionValueKind.Vector4 => LottieBindingValueKind.Vector4,
                LottieExpressionValueKind.Boolean => LottieBindingValueKind.Boolean,
                LottieExpressionValueKind.Text => LottieBindingValueKind.Text,
                _ => LottieBindingValueKind.Json
            };
            ReadOnlySpan<double> components = expression.Fallback.Components;
            var numeric = new Vector4(
                components.Length > 0 ? (float)components[0] : 0f,
                components.Length > 1 ? (float)components[1] : 0f,
                components.Length > 2 ? (float)components[2] : 0f,
                components.Length > 3 ? (float)components[3] : 0f);
            string text = kind switch
            {
                LottieBindingValueKind.Text => expression.Fallback.Text,
                LottieBindingValueKind.Json => expression.Fallback.Json,
                _ => string.Empty
            };
            return new LottieBinding(
                expression.Id,
                expression.PropertyPath,
                slotId,
                expression.ExpressionIndex,
                kind,
                numeric,
                expression.Fallback.Boolean,
                text,
                diagnostic);
        }

        private static JObject ResolveObjectPointer(JObject root, string pointer)
        {
            if (string.IsNullOrEmpty(pointer) || pointer[0] != '$')
                throw new FormatException($"Expression binding path '{pointer}' is not canonical.");
            JToken current = root;
            var offset = 1;
            while (offset < pointer.Length)
            {
                if (pointer[offset] != '/')
                    throw new FormatException($"Expression binding path '{pointer}' is malformed.");
                offset++;
                int end = pointer.IndexOf('/', offset);
                if (end < 0)
                    end = pointer.Length;
                string segment = pointer.Substring(offset, end - offset)
                    .Replace("~1", "/")
                    .Replace("~0", "~");
                if (current is JObject item)
                {
                    current = item[segment];
                }
                else if (current is JArray array &&
                         int.TryParse(segment, out int arrayIndex) &&
                         (uint)arrayIndex < (uint)array.Count)
                {
                    current = array[arrayIndex];
                }
                else
                {
                    current = null;
                }
                if (current == null)
                    throw new FormatException($"Expression binding path '{pointer}' does not resolve.");
                offset = end;
            }
            return current as JObject ?? throw new FormatException(
                $"Expression binding path '{pointer}' does not identify a property object.");
        }

        private static bool ContainsBinding(List<LottieBinding> bindings, string id)
        {
            for (var index = 0; index < bindings.Count; index++)
            {
                if (string.Equals(bindings[index].Id, id, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static string FindExpressionDiagnostic(
            ReadOnlySpan<LottieExpressionDiagnostic> diagnostics,
            string path)
        {
            for (var index = 0; index < diagnostics.Length; index++)
            {
                if (string.Equals(diagnostics[index].PropertyPath, path, StringComparison.Ordinal))
                    return diagnostics[index].Message;
            }
            return "Expression requires a runtime binding; the imported fallback remains active until assigned.";
        }

        private static string BuildExpressionDiagnostic(in LottieExpressionBakeResult result)
        {
            if (result.Diagnostics.Length == 0)
                return string.Empty;
            var message = new StringBuilder()
                .Append("Expressions: baked ").Append(result.BakedCount)
                .Append(", bindings ").Append(result.BindingCount).Append('.');
            for (var index = 0; index < result.Diagnostics.Length; index++)
            {
                LottieExpressionDiagnostic item = result.Diagnostics[index];
                if (item.Code == LottieExpressionDiagnosticCode.Baked)
                    continue;
                message.Append(" [").Append(item.PropertyPath).Append(": ")
                    .Append(item.Message).Append(']');
            }
            return message.ToString();
        }

        private static ulong StableBindingHash(string value)
        {
            const ulong offset = 14695981039346656037ul;
            const ulong prime = 1099511628211ul;
            ulong hash = offset;
            for (var index = 0; index < value.Length; index++)
            {
                char character = value[index];
                hash = (hash ^ (byte)character) * prime;
                hash = (hash ^ (byte)(character >> 8)) * prime;
            }
            return hash;
        }

        private static byte[] SerializeJson(JObject root)
        {
            return Encoding.UTF8.GetBytes(root.ToString(Newtonsoft.Json.Formatting.None));
        }

        private static string AppendDiagnostic(string first, string second)
        {
            if (string.IsNullOrEmpty(first))
                return second ?? string.Empty;
            if (string.IsNullOrEmpty(second))
                return first;
            return first + " " + second;
        }

        private static string BuildFeatureReport(JObject root, LottieCapabilityResult capability)
        {
            var frameRate = root.Value<float>("fr");
            var duration = (root.Value<float>("op") - root.Value<float>("ip")) / frameRate;
            var layers = root["layers"] as JArray;
            var shapeItems = CountShapeItems(layers);
            return $"{root.Value<int>("w")}x{root.Value<int>("h")}, " +
                   $"{frameRate:0.###} fps, {duration:0.###} s, " +
                   $"{layers?.Count ?? 0} layers, {shapeItems} shape items. {capability.Summary}";
        }

        private static int CountShapeItems(JToken token)
        {
            if (token == null)
                return 0;
            var count = 0;
            if (token is JObject item)
            {
                if (item["ty"]?.Type == JTokenType.String)
                    count++;
                foreach (var property in item.Properties())
                    count += CountShapeItems(property.Value);
                return count;
            }
            if (token is JArray array)
            {
                for (var i = 0; i < array.Count; i++)
                    count += CountShapeItems(array[i]);
            }
            return count;
        }

        private static string BuildDiagnostic(
            LottieCapabilityResult capability,
            string bakeDiagnostic,
            LottieFeature handledParityFeatures)
        {
            LottieFeature skippedFeatures = capability.Features & ~handledParityFeatures;
            var skipped = skippedFeatures == LottieFeature.None
                ? string.Empty
                : $"Managed fallback skips parity compositing for: {skippedFeatures}.";
            if (string.IsNullOrEmpty(bakeDiagnostic))
                return skipped;
            if (string.IsNullOrEmpty(skipped))
                return bakeDiagnostic;
            return skipped + " " + bakeDiagnostic;
        }
    }

    internal sealed class LottieJsonImporterSelector : AssetPostprocessor
    {
        [InitializeOnLoadMethod]
        private static void ScheduleExistingJsonScan()
        {
            EditorApplication.delayCall -= ScanExistingJsonAssets;
            EditorApplication.delayCall += ScanExistingJsonAssets;
        }

        private static void ScanExistingJsonAssets()
        {
            var textAssetGuids = AssetDatabase.FindAssets("t:TextAsset", new[] { "Assets" });
            for (var i = 0; i < textAssetGuids.Length; i++)
                UpdateImporterOverride(AssetDatabase.GUIDToAssetPath(textAssetGuids[i]));
        }

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            UpdateImporterOverrides(importedAssets);
            UpdateImporterOverrides(movedAssets);
        }

        private static void UpdateImporterOverrides(string[] assetPaths)
        {
            for (var i = 0; i < assetPaths.Length; i++)
            {
                UpdateImporterOverride(assetPaths[i]);
            }
        }

        private static void UpdateImporterOverride(string assetPath)
        {
            if (!string.Equals(Path.GetExtension(assetPath), ".json", StringComparison.OrdinalIgnoreCase))
                return;

            var usesLottieImporter = AssetDatabase.GetImporterOverride(assetPath) == typeof(LottieImporter);
            bool isLottie;
            try
            {
                var sourceBytes = File.ReadAllBytes(assetPath);
                try
                {
                    LottieContainer.Read(".json", sourceBytes);
                    isLottie = true;
                }
                catch (FormatException)
                {
                    isLottie = LottieContainer.LooksLikeLottieJson(sourceBytes);
                }
            }
            catch (Exception exception) when (
                exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Could not inspect JSON asset '{assetPath}' for Lottie content: {exception.Message}");
                return;
            }

            if (isLottie == usesLottieImporter)
                return;
            if (isLottie)
                AssetDatabase.SetImporterOverride<LottieImporter>(assetPath);
            else
                AssetDatabase.ClearImporterOverride(assetPath);
        }
    }
}
