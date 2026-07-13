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
    [ScriptedImporter(4, new[] { "tgs", "lottie" }, new[] { "json" })]
    internal sealed class LottieImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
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
                    var root = JObject.Parse(Encoding.UTF8.GetString(runtimeJson));
                    var capability = LottieCapabilityAnalysis.Analyze(root);
                    var animationName = root.Value<string>("nm") ?? animation.Id;
                    var frames = LottieMeshBaker.Bake(
                        root,
                        out var bakeDiagnostic,
                        out var handledParityFeatures);
                    var bakedIr = LottieBakedIrWriter.Write(frames);
                    var markers = ReadMarkers(root);
                    var featureReport = BuildFeatureReport(root, capability);
                    var diagnostic = BuildDiagnostic(
                        capability,
                        bakeDiagnostic,
                        handledParityFeatures);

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
                        runtimeJson,
                        markers,
                        BuildLayerRoutes(capability));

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
