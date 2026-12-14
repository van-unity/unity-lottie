using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public static class LottieUguiPerformanceBuild
    {
        private const string TemporaryFolder = "Assets/__LottiePhase5Performance";
        private const string TemporaryScenePath = TemporaryFolder + "/Performance.unity";
        private const string ManagedSourcePath = TemporaryFolder + "/ManagedSource.json";
        private const string MorphSourcePath = TemporaryFolder + "/RuntimeMorph.json";
        private const string HarnessTypeName =
            "BabyCheese.Lottie.Tests.LottieUguiPerformancePlayer, " +
            "BabyCheese.Lottie.Tests.UGUI";
        public static void BuildMacOS()
        {
            Build(
                BuildTarget.StandaloneOSX,
                NamedBuildTarget.Standalone,
                "macos",
                false);
        }

        public static void BuildAndroid()
        {
            Build(
                BuildTarget.Android,
                NamedBuildTarget.Android,
                "android",
                true);
        }

        private static void Build(
            BuildTarget target,
            NamedBuildTarget namedTarget,
            string artifactName,
            bool android)
        {
            ManagedStrippingLevel previousStripping =
                PlayerSettings.GetManagedStrippingLevel(namedTarget);
            ScriptingImplementation previousBackend =
                PlayerSettings.GetScriptingBackend(namedTarget);
            string previousIdentifier = PlayerSettings.GetApplicationIdentifier(namedTarget);
            string previousProductName = PlayerSettings.productName;
            AndroidArchitecture previousArchitectures =
                PlayerSettings.Android.targetArchitectures;
            bool previousAppBundle = EditorUserBuildSettings.buildAppBundle;
            bool previousDefaultGraphics = PlayerSettings.GetUseDefaultGraphicsAPIs(target);
            GraphicsDeviceType[] previousGraphics = PlayerSettings.GetGraphicsAPIs(target);
            try
            {
                PlayerSettings.productName = "Baby Cheese Lottie Phase 5";
                PlayerSettings.SetApplicationIdentifier(
                    namedTarget,
                    "com.babycheese.lottie.task7");
                PlayerSettings.SetManagedStrippingLevel(
                    namedTarget,
                    ManagedStrippingLevel.Low);
                PlayerSettings.SetScriptingBackend(
                    namedTarget,
                    android
                        ? ScriptingImplementation.IL2CPP
                        : ScriptingImplementation.Mono2x);
                if (android)
                {
                    PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                    EditorUserBuildSettings.buildAppBundle = false;
                    PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                    PlayerSettings.SetGraphicsAPIs(
                        target,
                        new[] { GraphicsDeviceType.Vulkan });
                }

                CreatePerformanceAssetsAndScene();
                string outputPath = Path.Combine(
                    GetEvidenceRoot(),
                    target == BuildTarget.Android
                        ? artifactName + ".apk"
                        : artifactName);
                string outputDirectory = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(outputDirectory))
                    Directory.CreateDirectory(outputDirectory);
                var options = new BuildPlayerOptions
                {
                    scenes = new[] { TemporaryScenePath },
                    locationPathName = outputPath,
                    target = target,
                    options = BuildOptions.Development |
                              BuildOptions.IncludeTestAssemblies |
                              BuildOptions.CleanBuildCache
                };
                BuildReport build = BuildPipeline.BuildPlayer(options);
                if (build.summary.result != BuildResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Phase 5 {target} performance player failed with " +
                        $"{build.summary.totalErrors} errors " +
                        $"and {build.summary.totalWarnings} warnings.");
                }
                Debug.Log(
                    $"UGUI_PHASE5_BUILD target={target};bytes={build.summary.totalSize};" +
                    $"duration={build.summary.totalTime};warnings={build.summary.totalWarnings}");
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (AssetDatabase.IsValidFolder(TemporaryFolder))
                    AssetDatabase.DeleteAsset(TemporaryFolder);
                PlayerSettings.SetManagedStrippingLevel(namedTarget, previousStripping);
                PlayerSettings.SetScriptingBackend(namedTarget, previousBackend);
                PlayerSettings.SetApplicationIdentifier(namedTarget, previousIdentifier);
                PlayerSettings.productName = previousProductName;
                PlayerSettings.Android.targetArchitectures = previousArchitectures;
                EditorUserBuildSettings.buildAppBundle = previousAppBundle;
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, previousDefaultGraphics);
                if (!previousDefaultGraphics && previousGraphics != null && previousGraphics.Length > 0)
                    PlayerSettings.SetGraphicsAPIs(target, previousGraphics);
                AssetDatabase.SaveAssets();
            }
            if (Application.isBatchMode)
                EditorApplication.Exit(0);
        }

        private static void CreatePerformanceAssetsAndScene()
        {
            if (AssetDatabase.IsValidFolder(TemporaryFolder))
                AssetDatabase.DeleteAsset(TemporaryFolder);
            AssetDatabase.CreateFolder("Assets", "__LottiePhase5Performance");

            File.WriteAllText(ManagedSourcePath, ManagedJson());
            LottieAsset managedSource = LoadValid(ManagedSourcePath);
            LottieAsset managed = CloneAtScale(
                managedSource,
                TemporaryFolder + "/Managed.asset",
                0.25f);
            File.WriteAllText(MorphSourcePath, MorphJson());
            AssetDatabase.ImportAsset(
                MorphSourcePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset morph = CloneAtScale(
                LoadValid(MorphSourcePath),
                TemporaryFolder + "/RuntimeMorph.asset",
                1f);
            LottieAsset scaleOne = CloneAtScale(
                managedSource,
                    TemporaryFolder + "/ManagedScale1.asset",
                1f);
            LottieAsset scaleQuarter = CloneAtScale(
                managedSource,
                    TemporaryFolder + "/ManagedScale025.asset",
                0.25f);
            LottieAsset[] references =
            {
                CloneAtScale(
                    managedSource,
                    TemporaryFolder + "/ReferenceScale025A.asset",
                    0.25f),
                CloneAtScale(
                    managedSource,
                    TemporaryFolder + "/ReferenceScale025B.asset",
                    0.25f),
                CloneAtScale(
                    managedSource,
                    TemporaryFolder + "/ReferenceScale025C.asset",
                    0.25f),
                CloneAtScale(
                    managedSource,
                    TemporaryFolder + "/ReferenceScale025D.asset",
                    0.25f)
            };

            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            var gameObject = new GameObject("Lottie Phase 5 Performance Player");
            Type harnessType = Type.GetType(HarnessTypeName, false);
            if (harnessType == null || !typeof(MonoBehaviour).IsAssignableFrom(harnessType))
            {
                throw new InvalidOperationException(
                    "The Phase 5 UGUI performance player was not compiled into its test assembly.");
            }
            Component harness = gameObject.AddComponent(harnessType);
            var serialized = new SerializedObject(harness);
            serialized.FindProperty("managedAsset").objectReferenceValue = managed;
            serialized.FindProperty("morphAsset").objectReferenceValue = morph;
            serialized.FindProperty("nativeScaleOneAsset").objectReferenceValue = scaleOne;
            serialized.FindProperty("nativeScaleQuarterAsset").objectReferenceValue = scaleQuarter;
            SerializedProperty referenceProperty = serialized.FindProperty("referenceNativeAssets");
            referenceProperty.arraySize = references.Length;
            for (var index = 0; index < references.Length; index++)
            {
                referenceProperty.GetArrayElementAtIndex(index).objectReferenceValue =
                    references[index];
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (!EditorSceneManager.SaveScene(scene, TemporaryScenePath))
                throw new InvalidOperationException("The Phase 5 performance scene could not be saved.");
            AssetDatabase.SaveAssets();
        }

        private static LottieAsset LoadValid(string path)
        {
            AssetDatabase.ImportAsset(
                path,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(path);
            if (asset == null || !asset.IsValid)
            {
                throw new InvalidOperationException(
                    $"Phase 5 requires a valid Lottie asset at '{path}': " +
                    (asset != null ? asset.ImportDiagnostic : "asset missing"));
            }
            return asset;
        }

        private static LottieAsset CloneAtScale(
            LottieAsset source,
            string path,
            float scale)
        {
            var clone = Object.Instantiate(source);
            clone.name = Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(clone, path);
            var serialized = new SerializedObject(clone);
            SerializedProperty scaleProperty = serialized.FindProperty("nativeRenderScale");
            if (scaleProperty == null)
                throw new InvalidOperationException("LottieAsset no longer serializes Native Render Scale.");
            scaleProperty.floatValue = scale;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(clone);
            return clone;
        }

        private static string MorphJson()
        {
            const string first =
                "{\"v\":[[8,8],[24,8],[24,24],[8,24]]," +
                "\"i\":[[0,0],[0,0],[0,0],[0,0]]," +
                "\"o\":[[0,0],[0,0],[0,0],[0,0]],\"c\":true}";
            const string second =
                "{\"v\":[[6,8],[26,8],[22,24],[10,24]]," +
                "\"i\":[[0,0],[0,0],[0,0],[0,0]]," +
                "\"o\":[[0,0],[0,0],[0,0],[0,0]],\"c\":true}";
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":10,\"op\":12," +
                   "\"w\":32,\"h\":32,\"layers\":[{\"ty\":4,\"ind\":1," +
                   "\"ip\":10,\"op\":12,\"st\":0,\"ks\":{" +
                   "\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[0,0]}," +
                   "\"s\":{\"a\":0,\"k\":[100,100]}," +
                   "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}," +
                   "\"shapes\":[{\"ty\":\"sh\",\"ks\":{\"a\":1,\"k\":[" +
                   "{\"t\":10,\"s\":[" + first + "],\"e\":[" + second + "]," +
                   "\"o\":{\"x\":[0.333333],\"y\":[0.333333]}," +
                   "\"i\":{\"x\":[0.666667],\"y\":[0.666667]}}," +
                   "{\"t\":11,\"s\":[" + second + "]}]}}," +
                   "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                   "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
        }

        private static string GetEvidenceRoot()
        {
            string configured = Environment.GetEnvironmentVariable("LOTTIE_PHASE5_EVIDENCE");
            return string.IsNullOrEmpty(configured)
                ? Path.GetFullPath(Path.Combine("Phase5Evidence", "performance-builds"))
                : configured;
        }

        private static string ManagedJson()
        {
            return "{\"v\":\"5.12.1\",\"nm\":\"Phase 5 performance smoke\",\"fr\":30," +
                   "\"ip\":0,\"op\":30,\"w\":32,\"h\":32,\"layers\":[{" +
                   "\"ty\":4,\"ind\":1,\"ip\":0,\"op\":30,\"st\":0," +
                   "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]},\"p\":{\"a\":0," +
                   "\"k\":[16,16]},\"s\":{\"a\":0,\"k\":[100,100]}," +
                   "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}," +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                   "\"s\":{\"a\":0,\"k\":[16,16]},\"r\":{\"a\":0,\"k\":0}}," +
                   "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[0,0.5,1,1]}," +
                   "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
        }
    }
}
