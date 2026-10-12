using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace BabyCheese.Lottie.Demo.Editor
{
    internal static class LottieGallerySetup
    {
        private const string MenuPath = "BabyCheese/Lottie/Demo/Add Gallery to Active Scene";
        private const string DirectoryPath = "Assets/LottieUIToolkitDemo";

        [MenuItem(MenuPath)]
        private static void AddToActiveScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded || PrefabStageUtility.GetCurrentPrefabStage() != null)
            {
                Debug.LogError("Open a regular scene before adding the Lottie gallery.");
                return;
            }

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                LottieGalleryScreen existing = root.GetComponentInChildren<LottieGalleryScreen>(true);
                if (existing == null)
                    continue;
                Selection.activeGameObject = existing.gameObject;
                Debug.Log("This scene already contains a Lottie animation gallery.", existing);
                return;
            }

            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(DirectoryPath + "/LottieGallery.uxml");
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(DirectoryPath + "/LottieGallery.tss");
            if (tree == null || theme == null)
            {
                Debug.LogError("The Lottie gallery UXML or theme is missing. Wait for asset import to finish.");
                return;
            }

            var animations = new List<LottieAsset>();
            string[] paths = Directory.GetFiles("Assets/TestLottie", "*.lottie", SearchOption.TopDirectoryOnly);
            Array.Sort(paths, StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                var asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(path.Replace('\\', '/'));
                if (asset == null)
                {
                    Debug.LogError($"The gallery animation has not imported: {path}");
                    return;
                }
                animations.Add(asset);
            }
            if (animations.Count == 0)
            {
                Debug.LogError("No imported animations were found in Assets/TestLottie.");
                return;
            }

            string panelPath = AssetDatabase.GenerateUniqueAssetPath(DirectoryPath + "/LottieGalleryPanelSettings.asset");
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.name = "Lottie Gallery Panel Settings";
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1440, 900);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0.5f;
            panel.sortingOrder = 100;
            panel.themeStyleSheet = theme;
            AssetDatabase.CreateAsset(panel, panelPath);

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Add Lottie UI Toolkit Gallery");
            var gallery = new GameObject("Lottie Animation Gallery");
            SceneManager.MoveGameObjectToScene(gallery, scene);
            Undo.RegisterCreatedObjectUndo(gallery, "Add Lottie UI Toolkit Gallery");
            var document = Undo.AddComponent<UIDocument>(gallery);
            document.panelSettings = panel;
            document.visualTreeAsset = tree;
            var screen = Undo.AddComponent<LottieGalleryScreen>(gallery);
            var serialized = new SerializedObject(screen);
            SerializedProperty assets = serialized.FindProperty("animations");
            assets.arraySize = animations.Count;
            for (int i = 0; i < animations.Count; i++)
                assets.GetArrayElementAtIndex(i).objectReferenceValue = animations[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssetIfDirty(panel);
            Selection.activeGameObject = gallery;
            Debug.Log($"Added the Lottie UI Toolkit gallery with {animations.Count} animations to {scene.name}. Save the scene and enter Play Mode.", gallery);
        }

        [MenuItem(MenuPath, true)]
        private static bool CanAddToActiveScene() => !EditorApplication.isPlayingOrWillChangePlaymode;
    }
}
