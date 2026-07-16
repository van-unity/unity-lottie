#if UNITY_EDITOR
using BabyCheese.Lottie.UGUI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieGraphicContractTests
    {
        private const string FixturePath = "Assets/TestLottie/Juggling ball.lottie";

        [Test]
        public void PublicComponentUsesCanvasOnlyAndDefaultsToAspectFit()
        {
            var gameObject = new GameObject(
                "Lottie Graphic Contract",
                typeof(RectTransform),
                typeof(CanvasRenderer));
            try
            {
                LottieGraphic graphic = gameObject.AddComponent<LottieGraphic>();

                Assert.That(graphic, Is.InstanceOf<MaskableGraphic>());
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
