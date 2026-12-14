using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace BabyCheese.Lottie.Editor
{
    internal sealed class LottieWebGLPluginBuild : IPreprocessBuildWithReport
    {
        private const string PluginRoot = "Packages/com.babycheese.lottie/Plugins/WebGL/";

        public int callbackOrder => 0;

        [InitializeOnLoadMethod]
        private static void Initialize()
        {
            EditorApplication.delayCall += () => Register(false);
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform == BuildTarget.WebGL)
                Register(true);
        }

        private static void Register(bool required)
        {
            var standard = AssetImporter.GetAtPath(
                PluginRoot + "libbabycheese-lottie-text.a") as PluginImporter;
            var wasm2023 = AssetImporter.GetAtPath(
                PluginRoot + "libbabycheese-lottie-text-wasm2023.a") as PluginImporter;
            if (standard == null || wasm2023 == null)
            {
                if (required)
                    throw new BuildFailedException("Baby Cheese Lottie WebGL Text archives are missing.");
                return;
            }

            // Native define constraints are unavailable on the minimum editor.
            // Evaluate the setting for each build, including consecutive mode changes.
            standard.SetIncludeInBuildDelegate(_ => !PlayerSettings.WebGL.wasm2023);
            wasm2023.SetIncludeInBuildDelegate(_ => PlayerSettings.WebGL.wasm2023);
        }
    }
}
