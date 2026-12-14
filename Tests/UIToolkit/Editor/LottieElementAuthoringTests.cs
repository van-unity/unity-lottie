using System;
using System.Collections;
using System.IO;
using BabyCheese.Lottie.UIToolkit;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Unity.Properties;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace BabyCheese.Lottie.Tests.UIToolkit
{
    public sealed class LottieElementAuthoringTests
    {
        private string testFolder;
        private string AssetPath => testFolder + "/animation.json";
        private string UxmlPath => testFolder + "/document.uxml";
        private EditorWindow window;
        private RenderPipelineAsset previousPipeline;
        private RenderPipelineAsset previousQualityPipeline;
        private UniversalRendererData renderer;
        private UniversalRenderPipelineAsset pipeline;

        [SetUp]
        public void SetUp()
        {
            string folderName = "__LottieToolkitAuthoring_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folderName);
            testFolder = "Assets/" + folderName;
            previousPipeline = GraphicsSettings.defaultRenderPipeline;
            previousQualityPipeline = QualitySettings.renderPipeline;
            renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            pipeline = UniversalRenderPipelineAsset.Create(renderer);
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null)
                window.Close();
            AssetDatabase.DeleteAsset(testFolder);
            GraphicsSettings.defaultRenderPipeline = previousPipeline;
            QualitySettings.renderPipeline = previousQualityPipeline;
            UnityEngine.Object.DestroyImmediate(pipeline);
            UnityEngine.Object.DestroyImmediate(renderer);
        }

        [Test]
        public void UxmlDeserializesAssetAndPlaybackAttributes()
        {
            LottieAsset asset = ImportAsset();
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid,
                out long localId), Is.True);
            string reference = $"project://database/{AssetPath}?fileID={localId}&amp;guid={guid}&amp;type=3";
            File.WriteAllText(UxmlPath,
                "<ui:UXML xmlns:ui=\"UnityEngine.UIElements\" xmlns:lottie=\"BabyCheese.Lottie.UIToolkit\">" +
                $"<lottie:LottieElement name=\"animation\" asset=\"{reference}\" " +
                "play-on-enable=\"false\" speed=\"1.75\" loop-mode=\"PingPong\" " +
                "backend-preference=\"Managed\" preserve-aspect=\"false\" tint=\"#4080BFFF\" />" +
                "</ui:UXML>");
            AssetDatabase.ImportAsset(UxmlPath, ImportAssetOptions.ForceSynchronousImport);
            var document = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            Assert.That(document, Is.Not.Null);
            LottieElement element = document.CloneTree().Q<LottieElement>("animation");
            Assert.That(element, Is.Not.Null, "The generated UXML serializer must register the element.");
            Assert.That(element.Asset, Is.SameAs(asset));
            Assert.That(element.PlayOnEnable, Is.False);
            Assert.That(element.Speed, Is.EqualTo(1.75f));
            Assert.That(element.LoopMode, Is.EqualTo(LottieLoopMode.PingPong));
            Assert.That(element.BackendPreference, Is.EqualTo(LottieBackendPreference.Managed));
            Assert.That(element.PreserveAspect, Is.False);
            Assert.That(element.Tint.r, Is.EqualTo(64f / 255f).Within(0.005f));
            Assert.That(element.Tint.g, Is.EqualTo(128f / 255f).Within(0.005f));
        }

        [UnityTest]
        public IEnumerator EditorPanelRendersManualFrameWithoutAutoplayOrSceneObjects()
        {
            var element = new LottieElement
            {
                Asset = ImportAsset(),
                BackendPreference = LottieBackendPreference.Managed,
                PlayOnEnable = true
            };
            window = ScriptableObject.CreateInstance<LottieElementTestWindow>();
            window.Show();
            yield return null;
            yield return null;
            int objectsBefore = Resources.FindObjectsOfTypeAll<GameObject>().Length;
            element.style.width = 240;
            element.style.height = 180;
            window.rootVisualElement.Add(element);
            yield return null;
            yield return null;
            Assert.That(element.panel, Is.Not.Null);
            Assert.That(element.IsPlaying, Is.False, "Editor attachment must not start runtime playback.");
            element.SeekNormalized(0.6f);
            Assert.That(element.NormalizedTime, Is.EqualTo(0.6f).Within(0.0001f));
            Assert.That(element.VertexCount, Is.GreaterThan(0));
            yield return null;
            Assert.That(element.NormalizedTime, Is.EqualTo(0.6f).Within(0.0001f));
            Assert.That(Resources.FindObjectsOfTypeAll<GameObject>().Length, Is.EqualTo(objectsBefore),
                "A UI Toolkit element must not create a hidden scene renderer, Canvas or Camera.");
            element.RemoveFromHierarchy();
            Assert.That(element.OutputTexture, Is.Null);
            Assert.That(element.VertexCount, Is.Zero);
            window.rootVisualElement.Add(element);
            element.SeekNormalized(0.3f);
            Assert.That(element.VertexCount, Is.GreaterThan(0));
            Assert.That(element.NormalizedTime, Is.EqualTo(0.3f).Within(0.0001f));
        }

        [UnityTest]
        public IEnumerator MappingUsesContentBoxAspectAndTopLeftCompositionCoordinates()
        {
            window = ScriptableObject.CreateInstance<LottieElementTestWindow>();
            window.Show();
            var element = new LottieElement
            {
                Asset = ImportAsset(),
                PlayOnEnable = false,
                BackendPreference = LottieBackendPreference.Managed
            };
            element.style.width = 220;
            element.style.height = 180;
            element.style.paddingLeft = 13;
            element.style.paddingRight = 7;
            element.style.paddingTop = 11;
            element.style.paddingBottom = 9;
            element.style.flexShrink = 0;
            window.rootVisualElement.Add(element);
            yield return null;
            yield return null;
            Rect content = element.contentRect;
            Assert.That(content.width, Is.GreaterThan(0));
            // Asset is 96 x 48, fitting into a 200 x 160 content box.
            Vector2 center = content.center;
            Assert.That(element.TryMapLocalPoint(center, out Vector2 composition, out bool over), Is.True);
            Assert.That(over, Is.True);
            Assert.That(composition.x, Is.EqualTo(48f).Within(0.01f));
            Assert.That(composition.y, Is.EqualTo(24f).Within(0.01f));
            var topLeft = new Vector2(content.xMin, content.center.y - content.width * 0.25f);
            Assert.That(element.TryMapLocalPoint(topLeft + Vector2.one, out composition, out over), Is.True);
            Assert.That(over, Is.True);
            Assert.That(composition.x, Is.LessThan(1f));
            Assert.That(composition.y, Is.LessThan(1f));
            Assert.That(element.TryMapLocalPoint(new Vector2(center.x, content.yMin + 1f),
                out composition, out over), Is.True);
            Assert.That(over, Is.False, "Letterbox padding must not count as animation content.");
            element.PreserveAspect = false;
            Assert.That(element.TryMapLocalPoint(new Vector2(content.xMin + 1f, content.yMin + 1f),
                out composition, out over), Is.True);
            Assert.That(over, Is.True);
            Assert.That(composition.y, Is.LessThan(1f));
        }

        [UnityTest]
        public IEnumerator RuntimeDataBindingsReadAttributesAndReceiveChangeNotifications()
        {
            LottieAsset asset = ImportAsset();
            var source = new LottieElementBindingSource { Asset = asset, Speed = 0.5f, Tint = Color.red };
            var target = new LottieElement { PlayOnEnable = false, BackendPreference = LottieBackendPreference.Managed };
            foreach (string property in new[] { nameof(LottieElement.Asset), nameof(LottieElement.Speed), nameof(LottieElement.Tint) })
            {
                target.SetBinding(property, new DataBinding
                {
                    dataSource = source,
                    dataSourcePath = new PropertyPath(property),
                    bindingMode = BindingMode.TwoWay,
                    updateTrigger = BindingUpdateTrigger.OnSourceChanged
                });
            }
            window = ScriptableObject.CreateInstance<LottieElementTestWindow>();
            window.Show();
            window.rootVisualElement.Add(target);
            yield return null;
            yield return null;
            Assert.That(target.Asset, Is.SameAs(asset));
            Assert.That(target.Speed, Is.EqualTo(0.5f));
            Assert.That(target.Tint, Is.EqualTo(Color.red));
            source.Speed = 1.75f;
            source.Tint = Color.blue;
            source.Asset = null;
            double deadline = EditorApplication.timeSinceStartup + 2d;
            while (target.Speed != 1.75f && EditorApplication.timeSinceStartup < deadline)
            {
                window.Repaint();
                yield return null;
            }
            Assert.That(target.Speed, Is.EqualTo(1.75f));
            Assert.That(target.Tint, Is.EqualTo(Color.blue));
            Assert.That(target.Asset, Is.Null);
            target.Speed = 2.25f;
            target.Tint = Color.green;
            deadline = EditorApplication.timeSinceStartup + 2d;
            while (source.Speed != 2.25f && EditorApplication.timeSinceStartup < deadline)
            {
                window.Repaint();
                yield return null;
            }
            Assert.That(source.Speed, Is.EqualTo(2.25f));
            Assert.That(source.Tint, Is.EqualTo(Color.green));
        }

        private LottieAsset ImportAsset()
        {
            File.WriteAllText(AssetPath,
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":60,\"w\":96,\"h\":48," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":60," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}},\"shapes\":[" +
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[48,24]},\"s\":{\"a\":0,\"k\":[80,32]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]},\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}");
            AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceSynchronousImport);
            var asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(AssetPath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            return asset;
        }
    }

    public sealed class LottieElementTestWindow : EditorWindow { }

    [GeneratePropertyBag]
    public sealed partial class LottieElementBindingSource : INotifyBindablePropertyChanged
    {
        private LottieAsset asset;
        private float speed;
        private Color tint;
        public event EventHandler<BindablePropertyChangedEventArgs> propertyChanged;

        [CreateProperty]
        public LottieAsset Asset
        {
            get => asset;
            set
            {
                if (asset == value) return;
                asset = value;
                propertyChanged?.Invoke(this, new BindablePropertyChangedEventArgs(nameof(Asset)));
            }
        }

        [CreateProperty]
        public float Speed
        {
            get => speed;
            set
            {
                if (speed == value) return;
                speed = value;
                propertyChanged?.Invoke(this, new BindablePropertyChangedEventArgs(nameof(Speed)));
            }
        }

        [CreateProperty]
        public Color Tint
        {
            get => tint;
            set
            {
                if (tint == value) return;
                tint = value;
                propertyChanged?.Invoke(this, new BindablePropertyChangedEventArgs(nameof(Tint)));
            }
        }
    }
}
