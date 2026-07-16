using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BabyCheese.Lottie.Tests
{
    /// <summary>Command-line high-stripping player build smoke used by release certification.</summary>
    public static class LottiePlayerBuildSmoke
    {
        private const string TemporaryFolder = "Assets/__LottieTask3BuildSmoke";
        private const string TemporaryAssetPath = TemporaryFolder + "/Smoke.asset";
        private const string TemporaryControllerPath = TemporaryFolder + "/SmokeController.asset";
        private const string TemporaryScenePath = TemporaryFolder + "/Smoke.unity";
        private const string SmokeTypeName =
            "BabyCheese.Lottie.Tests.LottieStateMachinePlayerSmoke, " +
            "BabyCheese.Lottie.Tests.PlayMode";
        private const string InputAdapterTypeName =
            "BabyCheese.Lottie.LottieInputSystemPointerAdapter, " +
            "BabyCheese.Lottie.InputSystem";
        private const string UguiSmokeTypeName =
            "BabyCheese.Lottie.Tests.LottieGraphicPlayerSmoke, " +
            "BabyCheese.Lottie.Tests.UGUI";

        public static void BuildAndroidArm64Il2CppHigh()
        {
            Build(
                BuildTarget.Android,
                NamedBuildTarget.Android,
                "/tmp/unity-lottie-task3-android/LottieTask3.apk",
                true);
        }

        public static void BuildWebGlHigh()
        {
            Build(
                BuildTarget.WebGL,
                NamedBuildTarget.WebGL,
                "/tmp/unity-lottie-task3-webgl",
                false);
        }

        private static void Build(
            BuildTarget target,
            NamedBuildTarget namedTarget,
            string outputPath,
            bool configureAndroid)
        {
            ManagedStrippingLevel previousStripping =
                PlayerSettings.GetManagedStrippingLevel(namedTarget);
            ScriptingImplementation previousBackend =
                PlayerSettings.GetScriptingBackend(namedTarget);
            AndroidArchitecture previousArchitectures =
                PlayerSettings.Android.targetArchitectures;
            bool previousAppBundle = EditorUserBuildSettings.buildAppBundle;
            try
            {
                PlayerSettings.SetManagedStrippingLevel(
                    namedTarget,
                    ManagedStrippingLevel.High);
                PlayerSettings.SetScriptingBackend(
                    namedTarget,
                    ScriptingImplementation.IL2CPP);
                if (configureAndroid)
                {
                    PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                    EditorUserBuildSettings.buildAppBundle = false;
                }

                CreateSmokeAssetsAndScene();
                string outputDirectory = target == BuildTarget.Android
                    ? Path.GetDirectoryName(outputPath)
                    : outputPath;
                if (!string.IsNullOrEmpty(outputDirectory))
                    Directory.CreateDirectory(outputDirectory);
                var options = new BuildPlayerOptions
                {
                    scenes = new[] { TemporaryScenePath },
                    locationPathName = outputPath,
                    target = target,
                    options = BuildOptions.CleanBuildCache | BuildOptions.IncludeTestAssemblies
                };
                BuildReport report = BuildPipeline.BuildPlayer(options);
                if (report.summary.result != BuildResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"{target} high-stripping smoke failed with " +
                        $"{report.summary.totalErrors} errors and " +
                        $"{report.summary.totalWarnings} warnings.");
                }
                Debug.Log(
                    $"Lottie Task 3 {target} high-stripping smoke succeeded: " +
                    $"{report.summary.totalSize} bytes in {report.summary.totalTime}.");
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (AssetDatabase.IsValidFolder(TemporaryFolder))
                    AssetDatabase.DeleteAsset(TemporaryFolder);
                PlayerSettings.SetManagedStrippingLevel(namedTarget, previousStripping);
                PlayerSettings.SetScriptingBackend(namedTarget, previousBackend);
                PlayerSettings.Android.targetArchitectures = previousArchitectures;
                EditorUserBuildSettings.buildAppBundle = previousAppBundle;
                AssetDatabase.SaveAssets();
            }
            if (Application.isBatchMode)
                EditorApplication.Exit(0);
        }

        private static void CreateSmokeAssetsAndScene()
        {
            if (AssetDatabase.IsValidFolder(TemporaryFolder))
                AssetDatabase.DeleteAsset(TemporaryFolder);
            AssetDatabase.CreateFolder("Assets", "__LottieTask3BuildSmoke");

            LottieAsset source = FindValidMotion();
            var motion = UnityEngine.Object.Instantiate(source);
            motion.name = "Task 3 Build Smoke Motion";
            AssetDatabase.CreateAsset(motion, TemporaryAssetPath);

            var state = new LottieAnimatorState("smoke", "smoke", motion, Vector2.zero);
            state.SetDotLottieV2Data(
                LottieAnimatorStateKind.Playback,
                motion.AnimationId,
                motion,
                true,
                false,
                false,
                0,
                true,
                false,
                false,
                false,
                true,
                LottieAnimatorPlaybackMode.Forward,
                true,
                1d,
                false,
                string.Empty,
                false,
                0u,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            controller.name = "Task 3 Build Smoke Controller";
            controller.SetDotLottieV2ImportedData(
                "task3-build-smoke",
                "Task 3 Build Smoke",
                true,
                "s/task3-build-smoke.json",
                "build-smoke",
                new byte[] { 1 },
                string.Empty,
                new[] { state },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>(),
                Array.Empty<LottieAnimatorInteraction>(),
                "smoke");
            AssetDatabase.CreateAsset(controller, TemporaryControllerPath);
            motion.SetEmbeddedControllers(new[] { controller }, controller);
            EditorUtility.SetDirty(motion);
            AssetDatabase.SaveAssets();

            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            var gameObject = new GameObject("Lottie Task 3 Player Smoke");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.PlayOnEnable = false;
            renderer.Asset = motion;
            renderer.SelectInitialEmbeddedStateMachine();

            Type smokeType = Type.GetType(SmokeTypeName, false);
            if (smokeType == null || !typeof(MonoBehaviour).IsAssignableFrom(smokeType))
            {
                throw new InvalidOperationException(
                    "The player API smoke component was not compiled into the PlayMode test assembly.");
            }
            Component smoke = gameObject.AddComponent(smokeType);
            var serializedSmoke = new SerializedObject(smoke);
            serializedSmoke.FindProperty("lottieRenderer").objectReferenceValue = renderer;
            serializedSmoke.ApplyModifiedPropertiesWithoutUndo();

            Type inputAdapterType = Type.GetType(InputAdapterTypeName, false);
            if (inputAdapterType == null ||
                !typeof(MonoBehaviour).IsAssignableFrom(inputAdapterType))
            {
                throw new InvalidOperationException(
                    "The optional Input System pointer adapter was not compiled for the build smoke.");
            }
            gameObject.AddComponent(inputAdapterType);

            var canvasObject = new GameObject(
                "Lottie Task 8 Canvas",
                typeof(Canvas),
                typeof(UnityEngine.UI.CanvasScaler));
            var graphicObject = new GameObject(
                "Lottie Task 8 Graphic",
                typeof(RectTransform));
            graphicObject.transform.SetParent(canvasObject.transform, false);
            var graphic = graphicObject.AddComponent<BabyCheese.Lottie.UGUI.LottieGraphic>();
            graphic.PlayOnEnable = false;
            graphic.Asset = motion;
            graphic.SelectInitialEmbeddedStateMachine();

            Type uguiSmokeType = Type.GetType(UguiSmokeTypeName, false);
            if (uguiSmokeType == null || !typeof(MonoBehaviour).IsAssignableFrom(uguiSmokeType))
            {
                throw new InvalidOperationException(
                    "The UGUI player API smoke component was not compiled into the UGUI test assembly.");
            }
            Component uguiSmoke = graphicObject.AddComponent(uguiSmokeType);
            var serializedUguiSmoke = new SerializedObject(uguiSmoke);
            serializedUguiSmoke.FindProperty("lottieGraphic").objectReferenceValue = graphic;
            serializedUguiSmoke.ApplyModifiedPropertiesWithoutUndo();
            if (!EditorSceneManager.SaveScene(scene, TemporaryScenePath))
                throw new InvalidOperationException("The temporary player smoke scene could not be saved.");
        }

        private static LottieAsset FindValidMotion()
        {
            string[] guids = AssetDatabase.FindAssets("t:LottieAsset");
            for (var index = 0; index < guids.Length; index++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[index]);
                LottieAsset candidate = AssetDatabase.LoadAssetAtPath<LottieAsset>(path);
                if (candidate != null && candidate.IsValid && candidate.DurationSeconds > 0f)
                    return candidate;
            }
            throw new InvalidOperationException(
                "The player build smoke requires one valid imported LottieAsset in the project.");
        }
    }
}
