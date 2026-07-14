using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    [CustomEditor(typeof(LottieImporter))]
    internal sealed class LottieImporterEditor : ScriptedImporterEditor
    {
        private bool inspectMissingFontSlots;

        // The imported object contains large baked buffers that must not be materialized just
        // because its importer settings are visible.
        public override bool showImportedObject => false;

        protected override bool useAssetDrawPreview => false;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            SerializedProperty fontMapProperty = serializedObject.FindProperty("fontMap");
            SerializedProperty nativeRenderScaleProperty =
                serializedObject.FindProperty("nativeRenderScale");
            EditorGUILayout.PropertyField(nativeRenderScaleProperty);
            EditorGUILayout.PropertyField(fontMapProperty);
            serializedObject.ApplyModifiedProperties();

            if (targets.Length == 1 && target is LottieImporter importer)
                DrawMissingFontSlots(importer, fontMapProperty);

            ApplyRevertGUI();
        }

        private void DrawMissingFontSlots(
            LottieImporter importer,
            SerializedProperty fontMapProperty)
        {
            if (!inspectMissingFontSlots)
            {
                if (!GUILayout.Button("Inspect Missing Font Slots"))
                    return;
                inspectMissingFontSlots = true;
            }

            var imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(importer.assetPath);
            string[] missingFonts = FindMissingFonts(imported);
            if (missingFonts.Length == 0)
                return;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Missing Lottie Fonts", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "These source font names currently use bundled Noto fallback. Assign a project " +
                "font to preserve the intended typeface deterministically on every target.",
                MessageType.Warning);

            var fontMap = fontMapProperty.objectReferenceValue as LottieFontMapAsset;
            if (fontMap == null)
            {
                if (GUILayout.Button("Create Font Map And Assign"))
                    CreateAndAssignFontMap(importer, fontMapProperty);
                return;
            }

            for (var index = 0; index < missingFonts.Length; index++)
            {
                string fontName = missingFonts[index];
                UnityEngine.Object current = fontMap.GetAssignedFontAsset(fontName);
                EditorGUI.BeginChangeCheck();
                UnityEngine.Object assigned = EditorGUILayout.ObjectField(
                    fontName,
                    current,
                    typeof(UnityEngine.Object),
                    false);
                if (!EditorGUI.EndChangeCheck())
                    continue;
                if (assigned != null && !IsSupportedFontAsset(assigned, out string failure))
                {
                    Debug.LogError(
                        $"Lottie font '{fontName}' was not assigned: {failure}",
                        importer);
                    continue;
                }

                Undo.RecordObject(fontMap, $"Assign Lottie font {fontName}");
                fontMap.AssignFontAsset(fontName, assigned);
                EditorUtility.SetDirty(fontMap);
                AssetDatabase.SaveAssetIfDirty(fontMap);
                importer.SaveAndReimport();
                GUIUtility.ExitGUI();
            }
        }

        private void CreateAndAssignFontMap(
            LottieImporter importer,
            SerializedProperty fontMapProperty)
        {
            string sourceDirectory = Path.GetDirectoryName(importer.assetPath)?.Replace(
                '\\', '/') ?? "Assets";
            if (!sourceDirectory.Equals("Assets", StringComparison.Ordinal) &&
                !sourceDirectory.StartsWith("Assets/", StringComparison.Ordinal))
            {
                sourceDirectory = "Assets";
            }
            string sourceName = Path.GetFileNameWithoutExtension(importer.assetPath);
            string mapPath = AssetDatabase.GenerateUniqueAssetPath(
                $"{sourceDirectory}/{sourceName} Font Map.asset");
            var map = CreateInstance<LottieFontMapAsset>();
            map.name = sourceName + " Font Map";
            AssetDatabase.CreateAsset(map, mapPath);

            Undo.RecordObject(importer, "Assign Lottie font map");
            fontMapProperty.objectReferenceValue = map;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            importer.SaveAndReimport();
            Selection.activeObject = map;
            GUIUtility.ExitGUI();
        }

        internal static string[] FindMissingFonts(LottieAsset asset)
        {
            return FindMissingFonts(asset?.TextPlan);
        }

        internal static string[] FindMissingFonts(LottieTextPlan plan)
        {
            if (plan == null)
                return Array.Empty<string>();

            var missing = new HashSet<string>(StringComparer.Ordinal);
            ReadOnlySpan<LottieTextLayerPlan> layers = plan.Layers;
            for (var layerIndex = 0; layerIndex < layers.Length; layerIndex++)
            {
                LottieTextLayerPlan layer = layers[layerIndex];
                if (layer == null)
                    continue;
                ReadOnlySpan<LottieTextDocumentKeyframe> documents = layer.Documents;
                for (var documentIndex = 0; documentIndex < documents.Length; documentIndex++)
                {
                    string requestedId = documents[documentIndex].FontId;
                    string resolvedId = documents[documentIndex].ResolvedFontId;
                    if (string.IsNullOrWhiteSpace(requestedId) ||
                        string.Equals(requestedId, resolvedId, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    if (UsesBundledFallback(plan, resolvedId))
                        missing.Add(requestedId);
                }
            }

            var result = new string[missing.Count];
            missing.CopyTo(result);
            Array.Sort(result, StringComparer.Ordinal);
            return result;
        }

        private static bool UsesBundledFallback(LottieTextPlan plan, string resolvedId)
        {
            ReadOnlySpan<LottieTextFontPlan> fonts = plan.Fonts;
            for (var index = 0; index < fonts.Length; index++)
            {
                LottieTextFontPlan font = fonts[index];
                if (font != null &&
                    font.Source == LottieFontSource.BundledNoto &&
                    string.Equals(font.Id, resolvedId, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsSupportedFontAsset(
            UnityEngine.Object candidate,
            out string failure)
        {
            string path = AssetDatabase.GetAssetPath(candidate);
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (!string.IsNullOrEmpty(path) &&
                extension is ".ttf" or ".otf" or ".ttc" or ".bytes")
            {
                failure = string.Empty;
                return true;
            }

            failure = "choose a project .ttf, .otf, .ttc, or raw .bytes font asset";
            return false;
        }
    }
}
