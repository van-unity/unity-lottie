using UnityEditor;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    [InitializeOnLoad]
    internal static class LottieNativeLifecycle
    {
        static LottieNativeLifecycle()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= ReleaseRenderers;
            AssemblyReloadEvents.beforeAssemblyReload += ReleaseRenderers;
            EditorApplication.quitting -= ReleaseRenderers;
            EditorApplication.quitting += ReleaseRenderers;
        }

        private static void ReleaseRenderers()
        {
            var renderers = Resources.FindObjectsOfTypeAll<LottieRenderer>();
            for (var i = 0; i < renderers.Length; i++)
                renderers[i].ReleaseResourcesForAssemblyReload();
        }
    }
}
