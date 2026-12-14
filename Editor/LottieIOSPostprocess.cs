#if UNITY_IOS
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace BabyCheese.Lottie.Editor
{
    internal static class LottieIOSPostprocess
    {
        private const string NativeFrameworkProjectPath =
            "Frameworks/com.babycheese.lottie/Plugins/iOS/BabyCheeseLottieNative.xcframework";

        [PostProcessBuild(1000)]
        public static void RemoveStaticArchiveFromEmbedPhase(BuildTarget target, string buildPath)
        {
            if (target != BuildTarget.iOS)
                return;

            var projectPath = PBXProject.GetPBXProjectPath(buildPath);
            var project = new PBXProject();
            project.ReadFromFile(projectPath);

            var frameworkGuid = project.FindFileGuidByProjectPath(NativeFrameworkProjectPath);
            if (string.IsNullOrEmpty(frameworkGuid))
            {
                throw new BuildFailedException(
                    $"The generated iOS project does not contain '{NativeFrameworkProjectPath}'.");
            }

            project.RemoveFileFromBuild(project.GetUnityMainTargetGuid(), frameworkGuid);
            project.WriteToFile(projectPath);
        }
    }
}
#endif
