using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace BabyCheese.Lottie.Samples.Editor
{
    internal static class UIToolkitPlaybackSampleSetup
    {
        private const string MenuPath =
            "BabyCheese/Lottie/Samples/Create UI Toolkit Playback Scene";

        [MenuItem(MenuPath)]
        private static void CreateScene()
        {
            string sampleDirectory = null;
            foreach (string guid in AssetDatabase.FindAssets("UIToolkitPlaybackSample t:MonoScript"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                if (script.GetClass() == typeof(UIToolkitPlaybackSample))
                {
                    sampleDirectory = Path.GetDirectoryName(path).Replace('\\', '/');
                    break;
                }
            }

            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                $"{sampleDirectory}/UIToolkitPlayback.uxml");
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(
                $"{sampleDirectory}/UIToolkitPlayback.tss");
            var animation = AssetDatabase.LoadAssetAtPath<LottieAsset>(
                $"{sampleDirectory}/UIToolkitPlayback.json");
            if (tree == null || theme == null || animation == null)
            {
                Debug.LogError(
                    "The UI Toolkit Playback sample is incomplete. Reimport the sample " +
                    "from Package Manager and wait for its animation and UXML to import.");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.name = "Lottie UI Toolkit Sample";
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1280, 800);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0.5f;
            panel.themeStyleSheet = theme;
            string panelPath = AssetDatabase.GenerateUniqueAssetPath(
                $"{sampleDirectory}/UIToolkitPlaybackPanelSettings.asset");
            AssetDatabase.CreateAsset(panel, panelPath);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var gameObject = new GameObject("Lottie UI Toolkit Sample");
            Undo.RegisterCreatedObjectUndo(gameObject, "Create Lottie UI Toolkit sample");
            var document = gameObject.AddComponent<UIDocument>();
            // Changing scenes unloads unreferenced assets, including the validated animation.
            // Resolve the persistent references after that boundary.
            document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(panelPath);
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                $"{sampleDirectory}/UIToolkitPlayback.uxml");
            var sample = gameObject.AddComponent<UIToolkitPlaybackSample>();
            var serializedSample = new SerializedObject(sample);
            serializedSample.FindProperty("lottieAsset").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<LottieAsset>($"{sampleDirectory}/UIToolkitPlayback.json");
            serializedSample.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = gameObject;
            Debug.Log("UI Toolkit Playback is ready. Save this scene, then enter Play Mode.", gameObject);
        }

        [MenuItem(MenuPath, true)]
        private static bool CanCreateScene() => !EditorApplication.isPlayingOrWillChangePlaymode;
    }
}
