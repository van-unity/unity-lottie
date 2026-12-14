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
        private const string TemporaryFolder = "Assets/__LottieTask5BuildSmoke";
        private const string TemporaryAssetPath = TemporaryFolder + "/Smoke.asset";
        private const string TemporaryControllerPath = TemporaryFolder + "/SmokeController.asset";
        private const string TemporaryMotionPath = TemporaryFolder + "/Smoke.json";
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
                "android-high",
                true,
                false);
        }

        public static void BuildAndroidArm64Il2CppHighWithInputSystem()
        {
            Build(
                BuildTarget.Android,
                NamedBuildTarget.Android,
                "android-high-input-system",
                true,
                true);
        }

        public static void BuildWebGlHigh()
        {
            Build(
                BuildTarget.WebGL,
                NamedBuildTarget.WebGL,
                "webgl-high",
                false,
                false);
        }

        private static void Build(
            BuildTarget target,
            NamedBuildTarget namedTarget,
            string artifactName,
            bool configureAndroid,
            bool includeInputSystem)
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

                CreateSmokeAssetsAndScene(includeInputSystem);
                string outputPath = Path.Combine(
                    GetEvidenceRoot(),
                    target == BuildTarget.Android
                        ? artifactName + ".apk"
                        : artifactName);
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
                        $"Phase 5 {target} high-stripping smoke failed with " +
                        $"{report.summary.totalErrors} errors and " +
                        $"{report.summary.totalWarnings} warnings.");
                }
                Debug.Log(
                    $"Lottie Phase 5 {target} high-stripping smoke succeeded: " +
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

        private static void CreateSmokeAssetsAndScene(bool includeInputSystem)
        {
            if (AssetDatabase.IsValidFolder(TemporaryFolder))
                AssetDatabase.DeleteAsset(TemporaryFolder);
            AssetDatabase.CreateFolder("Assets", "__LottieTask5BuildSmoke");

            File.WriteAllText(TemporaryMotionPath, SmokeJson());
            AssetDatabase.ImportAsset(
                TemporaryMotionPath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset source = AssetDatabase.LoadAssetAtPath<LottieAsset>(TemporaryMotionPath);
            if (source == null || !source.IsValid || source.DurationSeconds <= 0f)
            {
                throw new InvalidOperationException(
                    "The generated Phase 5 player smoke motion did not import as a valid asset: " +
                    (source != null ? source.ImportDiagnostic : "asset missing"));
            }
            var motion = UnityEngine.Object.Instantiate(source);
            motion.name = "Phase 5 Build Smoke Motion";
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
            controller.name = "Phase 5 Build Smoke Controller";
            controller.SetDotLottieV2ImportedData(
                "task5-build-smoke",
                "Phase 5 Build Smoke",
                true,
                "s/task5-build-smoke.json",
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
            var gameObject = new GameObject("Lottie Phase 5 Player Smoke");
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

            if (includeInputSystem)
            {
                Type inputAdapterType = Type.GetType(InputAdapterTypeName, false);
                if (inputAdapterType == null ||
                    !typeof(MonoBehaviour).IsAssignableFrom(inputAdapterType))
                {
                    throw new InvalidOperationException(
                        "The optional Input System pointer adapter was not compiled for the " +
                        "optional Phase 5 build smoke.");
                }
                gameObject.AddComponent(inputAdapterType);
            }

            var canvasObject = new GameObject(
                "Lottie Phase 5 Canvas",
                typeof(Canvas),
                typeof(UnityEngine.UI.CanvasScaler));
            var graphicObject = new GameObject(
                "Lottie Phase 5 Graphic",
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

        private static string GetEvidenceRoot()
        {
            string configured = Environment.GetEnvironmentVariable("LOTTIE_PHASE5_EVIDENCE");
            return string.IsNullOrEmpty(configured)
                ? Path.GetFullPath(Path.Combine("Phase5Evidence", "player-builds"))
                : configured;
        }

        private static string SmokeJson()
        {
            return "{\"v\":\"5.12.1\",\"nm\":\"Phase 5 build smoke\",\"fr\":30," +
                   "\"ip\":0,\"op\":30,\"w\":32,\"h\":32,\"layers\":[{" +
                   "\"ty\":4,\"ind\":1,\"ip\":0,\"op\":30,\"st\":0," +
                   "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]},\"p\":{\"a\":0," +
                   "\"k\":[16,16]},\"s\":{\"a\":0,\"k\":[100,100]}," +
                   "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}," +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                   "\"s\":{\"a\":0,\"k\":[16,16]},\"r\":{\"a\":0,\"k\":0}}," +
                   "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                   "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
        }
    }
}
