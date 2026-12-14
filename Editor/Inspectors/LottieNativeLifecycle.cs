using UnityEditor;
using UnityEngine;
using BabyCheese.Lottie.UGUI;
using BabyCheese.Lottie.UIToolkit;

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
            LottieElement.ReleaseResourcesForAssemblyReload();
            var renderers = Resources.FindObjectsOfTypeAll<LottieRenderer>();
            for (var i = 0; i < renderers.Length; i++)
                renderers[i].ReleaseResourcesForAssemblyReload();
            var graphics = Resources.FindObjectsOfTypeAll<LottieGraphic>();
            for (var i = 0; i < graphics.Length; i++)
                graphics[i].ReleaseResourcesForAssemblyReload();
        }
    }
}
