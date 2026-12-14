#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BabyCheese.Lottie.UGUI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieGraphicContractTests
    {
        private const string FixturePath =
            "Packages/com.babycheese.lottie/Tests/Fixtures/JugglingBall.json";

        [Test]
        public void PublicComponentUsesCanvasOnlyAndDefaultsToAspectFit()
        {
            var gameObject = new GameObject(
                "Lottie Graphic Contract",
                typeof(RectTransform));
            try
            {
                LottieGraphic graphic = gameObject.AddComponent<LottieGraphic>();

                Assert.That(graphic, Is.InstanceOf<MaskableGraphic>());
                Assert.That(gameObject.GetComponents<CanvasRenderer>(), Has.Length.EqualTo(1));
                Assert.That(graphic.PreserveAspect, Is.True);
                Assert.That(gameObject.GetComponent<LottieRenderer>(), Is.Null);
                Assert.That(gameObject.GetComponent<MeshFilter>(), Is.Null);
                Assert.That(gameObject.GetComponent<MeshRenderer>(), Is.Null);
                Assert.That(gameObject.GetComponent<Camera>(), Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void PublicRuntimeSurfaceMatchesRendererExceptWorldOnlyBehavior()
        {
            Type graphicType = typeof(LottieGraphic);
            Assert.That(typeof(IPointerMoveHandler).IsAssignableFrom(graphicType), Is.True);
            Assert.That(typeof(IPointerDownHandler).IsAssignableFrom(graphicType), Is.True);
            Assert.That(typeof(IPointerUpHandler).IsAssignableFrom(graphicType), Is.True);
            Assert.That(typeof(IPointerEnterHandler).IsAssignableFrom(graphicType), Is.True);
            Assert.That(typeof(IPointerExitHandler).IsAssignableFrom(graphicType), Is.True);
            Assert.That(typeof(IPointerClickHandler).IsAssignableFrom(graphicType), Is.True);
            Assert.That(typeof(IDragHandler).IsAssignableFrom(graphicType), Is.True);
            Assert.That(typeof(ICancelHandler).IsAssignableFrom(graphicType), Is.True);

            var worldOnlyProperties = new HashSet<string>
            {
                nameof(LottieRenderer.Billboard),
                nameof(LottieRenderer.MaterialOverride),
                nameof(LottieRenderer.LightingMode),
                nameof(LottieRenderer.SortingLayerName),
                nameof(LottieRenderer.SortingOrder)
            };
            const BindingFlags declared = BindingFlags.Public | BindingFlags.Instance |
                                          BindingFlags.Static | BindingFlags.DeclaredOnly;
            foreach (PropertyInfo property in typeof(LottieRenderer).GetProperties(declared))
            {
                if (worldOnlyProperties.Contains(property.Name))
                    continue;
                PropertyInfo candidate = graphicType.GetProperty(
                    property.Name,
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);
                Assert.That(candidate, Is.Not.Null, $"Missing property {property.Name}");
                Assert.That(candidate.PropertyType, Is.EqualTo(property.PropertyType));
                Assert.That(candidate.CanRead, Is.EqualTo(property.CanRead));
                Assert.That(candidate.CanWrite, Is.EqualTo(property.CanWrite));
            }

            foreach (EventInfo sourceEvent in typeof(LottieRenderer).GetEvents(declared))
            {
                EventInfo candidate = graphicType.GetEvent(sourceEvent.Name, declared);
                Assert.That(candidate, Is.Not.Null, $"Missing event {sourceEvent.Name}");
                Assert.That(candidate.EventHandlerType, Is.EqualTo(sourceEvent.EventHandlerType));
            }

            MethodInfo[] graphicMethods = graphicType.GetMethods(declared);
            foreach (MethodInfo method in typeof(LottieRenderer).GetMethods(declared))
            {
                if (method.IsSpecialName || method.Name == nameof(LottieRenderer.TryProjectPointerRay))
                    continue;
                Type[] parameterTypes = method.GetParameters()
                    .Select(parameter => parameter.ParameterType)
                    .ToArray();
                MethodInfo candidate = graphicMethods.FirstOrDefault(value =>
                    value.Name == method.Name &&
                    value.ReturnType == method.ReturnType &&
                    value.IsStatic == method.IsStatic &&
                    value.GetParameters().Select(parameter => parameter.ParameterType)
                        .SequenceEqual(parameterTypes));
                Assert.That(candidate, Is.Not.Null, $"Missing method {method}");
            }
        }

        [Test]
        public void CustomInspectorSerializesUndoAndOwnsNoPreviewResources()
        {
            Undo.ClearAll();
            var canvasObject = new GameObject("Inspector Canvas", typeof(Canvas));
            var gameObject = new GameObject(
                "Graphic Inspector",
                typeof(RectTransform),
                typeof(CanvasRenderer));
            UnityEditor.Editor inspector = null;
            try
            {
                gameObject.transform.SetParent(canvasObject.transform, false);
                var graphic = gameObject.AddComponent<LottieGraphic>();
                int chunksBefore = Resources.FindObjectsOfTypeAll<LottieCanvasChunkGraphic>().Length;
                inspector = UnityEditor.Editor.CreateEditor(
                    graphic,
                    typeof(BabyCheese.Lottie.Editor.LottieGraphicEditor));
                Assert.That(
                    inspector,
                    Is.TypeOf<BabyCheese.Lottie.Editor.LottieGraphicEditor>());

                var serialized = new SerializedObject(graphic);
                Assert.That(serialized.FindProperty("asset"), Is.Not.Null);
                Assert.That(serialized.FindProperty("controller"), Is.Not.Null);
                Assert.That(serialized.FindProperty("preserveAspect"), Is.Not.Null);
                Assert.That(serialized.FindProperty("backgroundColor"), Is.Not.Null);
                Assert.That(serialized.FindProperty("embeddedStateMachineId"), Is.Not.Null);
                Assert.That(serialized.FindProperty("openUrlPolicy"), Is.Not.Null);
                Assert.That(serialized.FindProperty("m_Color"), Is.Not.Null);
                Assert.That(serialized.FindProperty("m_RaycastTarget"), Is.Not.Null);

                serialized.FindProperty("preserveAspect").boolValue = false;
                Assert.That(serialized.ApplyModifiedProperties(), Is.True);
                Assert.That(graphic.PreserveAspect, Is.False);
                Undo.PerformUndo();
                serialized.Update();
                Assert.That(graphic.PreserveAspect, Is.True);

                Object.DestroyImmediate(inspector);
                inspector = null;
                Assert.That(
                    Resources.FindObjectsOfTypeAll<LottieCanvasChunkGraphic>().Length,
                    Is.EqualTo(chunksBefore));
            }
            finally
            {
                if (inspector != null)
                    Object.DestroyImmediate(inspector);
                Object.DestroyImmediate(canvasObject);
                Undo.ClearAll();
            }
        }

        [Test]
        public void NativeSizeUsesCompositionPixelsAsUiUnits()
        {
            LottieAsset asset = LoadFixture();
            var canvasObject = new GameObject("Canvas", typeof(Canvas));
            var gameObject = new GameObject(
                "Lottie Graphic Native Size",
                typeof(RectTransform),
                typeof(CanvasRenderer));
            try
            {
                gameObject.transform.SetParent(canvasObject.transform, false);
                LottieGraphic graphic = gameObject.AddComponent<LottieGraphic>();
                graphic.BackendPreference = LottieBackendPreference.Managed;
                graphic.Asset = asset;
                graphic.SetNativeSize();

                Assert.That(graphic.rectTransform.rect.width, Is.EqualTo(asset.Width).Within(0.001f));
                Assert.That(graphic.rectTransform.rect.height, Is.EqualTo(asset.Height).Within(0.001f));
                Assert.That(gameObject.GetComponentInChildren<LottieRenderer>(true), Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(canvasObject);
            }
        }

        [UnityTest]
        public IEnumerator SerializedNativePreviewEditPreservesTimeAndPresentation()
        {
#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
            LogAssert.Expect(LogType.Log, new Regex("^Lottie import '" + Regex.Escape(FixturePath) + "' \\["));
            LottieAsset asset = LoadFixture();
            var canvasObject = new GameObject("Serialized Preview Canvas", typeof(Canvas));
            var gameObject = new GameObject(
                "Serialized Native Preview",
                typeof(RectTransform),
                typeof(CanvasRenderer));
            bool validationCycleCompleted = false;
            void MarkValidationCycleCompleted() => validationCycleCompleted = true;
            try
            {
                gameObject.transform.SetParent(canvasObject.transform, false);
                var graphic = gameObject.AddComponent<LottieGraphic>();
                graphic.BackendPreference = LottieBackendPreference.Native;
                graphic.Asset = asset;
                graphic.SeekNormalized(0.37f);
                float previewTime = graphic.TimeSeconds;
                Assert.That(graphic.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                Assert.That(graphic.VertexCount, Is.GreaterThan(0));
                int chunksBefore = graphic.GetComponentsInChildren<LottieCanvasChunkGraphic>(true).Length;

                var serialized = new SerializedObject(graphic);
                serialized.FindProperty("speed").floatValue = 2f;
                serialized.FindProperty("preserveAspect").boolValue = false;
                Assert.That(serialized.ApplyModifiedPropertiesWithoutUndo(), Is.True);

                EditorApplication.delayCall += MarkValidationCycleCompleted;
                double validationDeadline = EditorApplication.timeSinceStartup + 5d;
                while (!validationCycleCompleted &&
                       EditorApplication.timeSinceStartup < validationDeadline)
                    yield return null;

                Assert.That(validationCycleCompleted, Is.True, "The editor validation callback did not run.");
                Assert.That(graphic.Speed, Is.EqualTo(2f));
                Assert.That(graphic.PreserveAspect, Is.False);
                Assert.That(graphic.TimeSeconds, Is.EqualTo(previewTime).Within(0.0001f));
                Assert.That(graphic.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                Assert.That(graphic.VertexCount, Is.GreaterThan(0));
                Assert.That(
                    graphic.GetComponentsInChildren<LottieCanvasChunkGraphic>(true).Length,
                    Is.EqualTo(chunksBefore));
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                EditorApplication.delayCall -= MarkValidationCycleCompleted;
                Object.DestroyImmediate(canvasObject);
            }
#else
            Assert.Ignore("Native preview validation requires the packaged macOS native renderer.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator QueuedPreviewValidationKeepsDisabledOrDestroyedGraphicsReleased()
        {
            LogAssert.Expect(LogType.Log, new Regex("^Lottie import '" + Regex.Escape(FixturePath) + "' \\["));
            LottieAsset asset = LoadFixture();
            foreach (bool destroy in new[] { false, true })
            {
                var canvasObject = new GameObject("Validation Lifecycle Canvas", typeof(Canvas));
                var gameObject = new GameObject(
                    "Validation Lifecycle Graphic",
                    typeof(RectTransform),
                    typeof(CanvasRenderer));
                bool validationCycleCompleted = false;
                void MarkValidationCycleCompleted() => validationCycleCompleted = true;
                try
                {
                    gameObject.transform.SetParent(canvasObject.transform, false);
                    var graphic = gameObject.AddComponent<LottieGraphic>();
                    graphic.BackendPreference = LottieBackendPreference.Managed;
                    graphic.Asset = asset;
                    Assert.That(graphic.VertexCount, Is.GreaterThan(0));

                    var serialized = new SerializedObject(graphic);
                    serialized.FindProperty("speed").floatValue = 2f;
                    Assert.That(serialized.ApplyModifiedPropertiesWithoutUndo(), Is.True);
                    if (destroy)
                        Object.DestroyImmediate(canvasObject);
                    else
                        graphic.enabled = false;

                    EditorApplication.delayCall += MarkValidationCycleCompleted;
                    double validationDeadline = EditorApplication.timeSinceStartup + 5d;
                    while (!validationCycleCompleted &&
                           EditorApplication.timeSinceStartup < validationDeadline)
                        yield return null;

                    Assert.That(validationCycleCompleted, Is.True, "The editor validation callback did not run.");
                    if (!destroy)
                    {
                        Assert.That(
                            graphic.GetComponentsInChildren<LottieCanvasChunkGraphic>(true),
                            Is.Empty);
                        graphic.enabled = true;
                        Assert.That(graphic.Speed, Is.EqualTo(2f));
                        Assert.That(graphic.VertexCount, Is.GreaterThan(0));
                    }
                    LogAssert.NoUnexpectedReceived();
                }
                finally
                {
                    EditorApplication.delayCall -= MarkValidationCycleCompleted;
                    if (canvasObject != null)
                        Object.DestroyImmediate(canvasObject);
                }
            }
        }

        [Test]
        public void PackageShaderExposesStandardMaskAndClipContract()
        {
            Shader shader = Shader.Find("BabyCheese/Lottie/UI");
            Assert.That(shader, Is.Not.Null);
            var material = new Material(shader);
            try
            {
                Assert.That(material.HasProperty("_Stencil"), Is.True);
                Assert.That(material.HasProperty("_StencilComp"), Is.True);
                Assert.That(material.HasProperty("_StencilReadMask"), Is.True);
                Assert.That(material.HasProperty("_StencilWriteMask"), Is.True);
                Assert.That(material.HasProperty("_ColorMask"), Is.True);
                Assert.That(material.HasProperty("_UseUIAlphaClip"), Is.True);
                Assert.That(material.HasProperty("_LottieGradientAtlas"), Is.True);
                Assert.That(material.HasProperty("_UseTexture"), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void RectTransformMappingFitsOrStretchesWithoutChangingPivot()
        {
            LottieAsset asset = LoadFixture();
            var canvasObject = new GameObject("Canvas", typeof(Canvas));
            var gameObject = new GameObject(
                "Lottie Graphic Layout",
                typeof(RectTransform),
                typeof(CanvasRenderer));
            try
            {
                gameObject.transform.SetParent(canvasObject.transform, false);
                var graphic = gameObject.AddComponent<LottieGraphic>();
                graphic.BackendPreference = LottieBackendPreference.Managed;
                graphic.rectTransform.pivot = new Vector2(0.2f, 0.8f);
                graphic.rectTransform.sizeDelta = new Vector2(1000f, 300f);
                graphic.Asset = asset;
                var chunk = graphic.GetComponentInChildren<LottieCanvasChunkGraphic>(true);

                float fit = Mathf.Min(1000f / asset.Width, 300f / asset.Height) * 100f;
                Assert.That(chunk.rectTransform.localScale.x, Is.EqualTo(fit).Within(0.001f));
                Assert.That(chunk.rectTransform.localScale.y, Is.EqualTo(fit).Within(0.001f));
                Assert.That(chunk.rectTransform.anchoredPosition, Is.EqualTo(Vector2.zero));
                Assert.That(graphic.rectTransform.pivot, Is.EqualTo(new Vector2(0.2f, 0.8f)));

                graphic.PreserveAspect = false;
                Assert.That(
                    chunk.rectTransform.localScale.x,
                    Is.EqualTo(1000f / asset.Width * 100f).Within(0.001f));
                Assert.That(
                    chunk.rectTransform.localScale.y,
                    Is.EqualTo(300f / asset.Height * 100f).Within(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(canvasObject);
            }
        }

        private static LottieAsset LoadFixture()
        {
            AssetDatabase.ImportAsset(
                FixturePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(FixturePath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            return asset;
        }
    }
}
#endif
