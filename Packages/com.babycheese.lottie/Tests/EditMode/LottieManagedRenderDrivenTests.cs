using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieManagedRenderDrivenTests
    {
        private const string StaticGeometryPath = "Assets/__BabyCheeseRenderDrivenStatic.json";
        private const string MorphGeometryPath = "Assets/__BabyCheeseRenderDrivenMorph.json";
        private const string PathMorphPath = "Assets/__BabyCheeseRenderDrivenPathMorph.json";
        private const string GradientPath = "Assets/__BabyCheeseRenderDrivenGradient.json";
        private const string UnsupportedParentPath = "Assets/__BabyCheeseRenderDrivenParent.json";
        private const string TimedLayerPath = "Assets/__BabyCheeseRenderDrivenTimed.json";
        private const string PartialParentPath = "Assets/__BabyCheeseRenderDrivenPartialParent.json";

        [TearDown]
        public void DeleteProbes()
        {
            if (File.Exists(StaticGeometryPath))
                AssetDatabase.DeleteAsset(StaticGeometryPath);
            if (File.Exists(MorphGeometryPath))
                AssetDatabase.DeleteAsset(MorphGeometryPath);
            if (File.Exists(PathMorphPath))
                AssetDatabase.DeleteAsset(PathMorphPath);
            if (File.Exists(GradientPath))
                AssetDatabase.DeleteAsset(GradientPath);
            if (File.Exists(UnsupportedParentPath))
                AssetDatabase.DeleteAsset(UnsupportedParentPath);
            if (File.Exists(TimedLayerPath))
                AssetDatabase.DeleteAsset(TimedLayerPath);
            if (File.Exists(PartialParentPath))
                AssetDatabase.DeleteAsset(PartialParentPath);
        }

        [Test]
        public void StaticGeometryUsesExactLpirTransformOpacityColorBindingAndZeroGc()
        {
            LottieAsset asset = Import(StaticGeometryPath, false);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.Bindings.Length, Is.EqualTo(1));
            var gameObject = new GameObject("Render-driven managed Lottie");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                renderer.SeekFrame(10.5f);

                var properties = new MaterialPropertyBlock();
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Vector4 row0 = properties.GetVector("_LottieLayerRow0_0");
                Vector4 row1 = properties.GetVector("_LottieLayerRow1_0");
                Vector4 style = properties.GetVector("_LottieLayerStyle_0");
                Assert.That(row0.w, Is.EqualTo(2f), "The single solid color should be shader-driven.");
                Assert.That(row0.x, Is.EqualTo(1f).Within(0.0001f));
                Assert.That(row1.y, Is.EqualTo(1f).Within(0.0001f));
                Assert.That(row0.z, Is.EqualTo(0.05f).Within(0.001f));
                Assert.That(style.w, Is.EqualTo(0.75f).Within(0.001f));
                Assert.That(properties.GetFloat("_LottieFrame"), Is.Zero);

                LottieBinding binding = asset.Bindings[0];
                Assert.That(renderer.TrySetBinding(binding.Id, Color.blue), Is.True);
                renderer.MeshRenderer.GetPropertyBlock(properties);
                style = properties.GetVector("_LottieLayerStyle_0");
                Assert.That(style.x, Is.Zero.Within(0.0001f));
                Assert.That(style.y, Is.Zero.Within(0.0001f));
                Assert.That(style.z, Is.EqualTo(1f).Within(0.0001f));
                ulong colorId = LottieAsset.ComputePropertyId(binding.PropertyPath.AsSpan());
                Assert.That(renderer.TryGetEvaluatedProperty(colorId, out Vector4 evaluated), Is.True);
                Assert.That(evaluated.z, Is.EqualTo(1f).Within(0.0001f));

                renderer.SeekFrame(10.25f);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (var iteration = 0; iteration < 64; iteration++)
                    renderer.SeekFrame(10f + (iteration & 1) * 0.75f);
                Assert.That(
                    GC.GetAllocatedBytesForCurrentThread() - before,
                    Is.Zero,
                    "Exact LPIR-driven layer updates allocated managed memory.");

                Assert.That(renderer.ResetBinding(binding.Id), Is.True);
                renderer.MeshRenderer.GetPropertyBlock(properties);
                style = properties.GetVector("_LottieLayerStyle_0");
                Assert.That(style.x, Is.EqualTo(1f).Within(0.0001f));
                Assert.That(style.z, Is.Zero.Within(0.0001f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void GeometryAffectingAnimationRetainsBakedFrameSelection()
        {
            LottieAsset asset = Import(MorphGeometryPath, true);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            var gameObject = new GameObject("Morphing managed Lottie");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                renderer.SeekFrame(11f);

                var properties = new MaterialPropertyBlock();
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Assert.That(properties.GetVector("_LottieLayerRow0_0").w, Is.Zero);
                Assert.That(properties.GetFloat("_LottieFrame"), Is.EqualTo(1f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ConstantCountPathMorphRetainsBakedFrameSelection()
        {
            AssertBakedFrameFallback(PathMorphPath, PathMorphJson(), 0);
        }

        [Test]
        public void AnimatedGradientPayloadRetainsBakedFrameSelection()
        {
            AssertBakedFrameFallback(GradientPath, AnimatedGradientJson(), 0);
        }

        [Test]
        public void UnsupportedStaticThreeDimensionalParentDisablesChildDriving()
        {
            AssertBakedFrameFallback(UnsupportedParentPath, UnsupportedParentJson(), 0);
        }

        [Test]
        public void NonDefaultShapeTimingIsConservativelyNotShaderDriven()
        {
            AssertBakedFrameFallback(TimedLayerPath, TimedLayerJson(), 0);
        }

        [Test]
        public void ParentBindingRejectsPartialManagedScene()
        {
            LottieAsset asset = ImportRaw(PartialParentPath, PartialParentJson());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.Bindings.Length, Is.EqualTo(1));
            var gameObject = new GameObject("Partial managed parent binding probe");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                var properties = new MaterialPropertyBlock();
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Assert.That(properties.GetVector("_LottieLayerRow0_0").w, Is.GreaterThan(0.5f));
                Assert.That(properties.GetVector("_LottieLayerRow0_1").w, Is.Zero);

                LogAssert.Expect(
                    LogType.Warning,
                    $"Lottie asset '{asset.name}' has a binding that cannot drive its managed static-geometry " +
                    "transform, opacity, or single-solid-color channels. Select the native backend for arbitrary " +
                    "property or text bindings; unsupported managed channels remain at their deterministic fallback.");
                Assert.That(
                    renderer.TrySetBinding(asset.Bindings[0].Id, new Vector2(5f, 0f)),
                    Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        private static void AssertBakedFrameFallback(string path, string json, int owner)
        {
            LottieAsset asset = ImportRaw(path, json);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            var gameObject = new GameObject("Managed Lottie fallback probe");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                renderer.SeekFrame(11f);

                var properties = new MaterialPropertyBlock();
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Assert.That(properties.GetVector($"_LottieLayerRow0_{owner}").w, Is.Zero);
                Assert.That(properties.GetFloat("_LottieFrame"), Is.EqualTo(1f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        private static LottieAsset Import(string path, bool animateSize)
        {
            string size = animateSize
                ? "{\"a\":1,\"k\":[{\"t\":10,\"s\":[12,12],\"e\":[24,12]," +
                  "\"o\":{\"x\":[0.333333],\"y\":[0.333333]}}," +
                  "{\"t\":11,\"s\":[24,12],\"i\":{\"x\":[0.666667],\"y\":[0.666667]}}]}"
                : "{\"a\":0,\"k\":[12,12]}";
            string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":10,\"op\":12,\"w\":32,\"h\":32," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":10,\"op\":12,\"st\":0," +
                "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"p\":{\"a\":1,\"k\":[{\"t\":10,\"s\":[0,0],\"e\":[10,0]," +
                "\"o\":{\"x\":[0.333333],\"y\":[0.333333]}}," +
                "{\"t\":11,\"s\":[10,0],\"i\":{\"x\":[0.666667],\"y\":[0.666667]}}]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
                "\"o\":{\"a\":1,\"k\":[{\"t\":10,\"s\":[100],\"e\":[50]," +
                "\"o\":{\"x\":[0.333333],\"y\":[0.333333]}}," +
                "{\"t\":11,\"s\":[50],\"i\":{\"x\":[0.666667],\"y\":[0.666667]}}]}}," +
                "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]},\"s\":" +
                size + ",\"r\":{\"a\":0,\"k\":0}},{\"ty\":\"fl\"," +
                "\"c\":{\"a\":0,\"k\":[1,0,0,1],\"x\":\"data.color\"}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
            return ImportRaw(path, json);
        }

        private static LottieAsset ImportRaw(string path, string json)
        {
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes(json));
            AssetDatabase.ImportAsset(
                path,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(path);
            Assert.That(asset, Is.Not.Null);
            return asset;
        }

        private static string PathMorphJson()
        {
            const string first =
                "{\"v\":[[8,8],[24,8],[24,24],[8,24]]," +
                "\"i\":[[0,0],[0,0],[0,0],[0,0]]," +
                "\"o\":[[0,0],[0,0],[0,0],[0,0]],\"c\":true}";
            const string second =
                "{\"v\":[[6,8],[26,8],[22,24],[10,24]]," +
                "\"i\":[[0,0],[0,0],[0,0],[0,0]]," +
                "\"o\":[[0,0],[0,0],[0,0],[0,0]],\"c\":true}";
            return ShapePrefix() +
                   "\"shapes\":[{\"ty\":\"sh\",\"ks\":{\"a\":1,\"k\":[" +
                   "{\"t\":10,\"s\":[" + first + "],\"e\":[" + second + "]}," +
                   "{\"t\":11,\"s\":[" + second + "]}]}}," +
                   SolidRedFill() + "]}]}";
        }

        private static string AnimatedGradientJson()
        {
            return ShapePrefix() +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                   "\"s\":{\"a\":0,\"k\":[16,16]},\"r\":{\"a\":0,\"k\":0}}," +
                   "{\"ty\":\"gf\",\"o\":{\"a\":0,\"k\":100},\"r\":1,\"t\":1," +
                   "\"s\":{\"a\":0,\"k\":[8,16]},\"e\":{\"a\":0,\"k\":[24,16]}," +
                   "\"g\":{\"p\":2,\"k\":{\"a\":1,\"k\":[" +
                   "{\"t\":10,\"s\":[0,1,0,0,1,0,0,1]," +
                   "\"e\":[0,0,0,1,1,0,1,0]}," +
                   "{\"t\":11,\"s\":[0,0,0,1,1,0,1,0]}]}}}]}]}";
        }

        private static string UnsupportedParentJson()
        {
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":10,\"op\":12,\"w\":32,\"h\":32," +
                   "\"layers\":[{\"ty\":4,\"ind\":2,\"parent\":1,\"ip\":10,\"op\":12," +
                   StaticTransform() +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                   "\"s\":{\"a\":0,\"k\":[12,12]},\"r\":{\"a\":0,\"k\":0}}," +
                   SolidRedFill() + "]}," +
                   "{\"ty\":3,\"ind\":1,\"ddd\":1,\"ip\":10,\"op\":12," +
                   "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[0,0,0]}," +
                   "\"s\":{\"a\":0,\"k\":[100,100,100]}," +
                   "\"rx\":{\"a\":0,\"k\":30},\"ry\":{\"a\":0,\"k\":0}," +
                   "\"rz\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}}]}";
        }

        private static string TimedLayerJson()
        {
            return ShapePrefix("\"st\":2,\"sr\":2,") +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                   "\"s\":{\"a\":0,\"k\":[12,12]},\"r\":{\"a\":0,\"k\":0}}," +
                   SolidRedFill() + "]}]}";
        }

        private static string PartialParentJson()
        {
            const string animatedSize =
                "{\"a\":1,\"k\":[{\"t\":10,\"s\":[10,10],\"e\":[16,10]}," +
                "{\"t\":11,\"s\":[16,10]}]}";
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":10,\"op\":12,\"w\":32,\"h\":32," +
                   "\"layers\":[" +
                   ChildShape(2, 10, "{\"a\":0,\"k\":[10,10]}") + "," +
                   ChildShape(3, 22, animatedSize) + "," +
                   "{\"ty\":3,\"ind\":10,\"ip\":10,\"op\":12," +
                   "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[0,0],\"x\":\"data.parentPosition\"}," +
                   "\"s\":{\"a\":0,\"k\":[100,100]}," +
                   "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}}]}";
        }

        private static string ChildShape(int layerId, int positionX, string size)
        {
            return "{\"ty\":4,\"ind\":" + layerId + ",\"parent\":10,\"ip\":10,\"op\":12," +
                   "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[0,0]}," +
                   "\"s\":{\"a\":0,\"k\":[100,100]}," +
                   "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}," +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[" +
                   positionX + ",16]},\"s\":" + size + ",\"r\":{\"a\":0,\"k\":0}}," +
                   SolidRedFill() + "]}";
        }

        private static string ShapePrefix(string extraLayerFields = "")
        {
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":10,\"op\":12,\"w\":32,\"h\":32," +
                   "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":10,\"op\":12," +
                   extraLayerFields + StaticTransform();
        }

        private static string StaticTransform()
        {
            return "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[0,0]}," +
                   "\"s\":{\"a\":0,\"k\":[100,100]}," +
                   "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}},";
        }

        private static string SolidRedFill()
        {
            return "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                   "\"o\":{\"a\":0,\"k\":100},\"r\":1}";
        }
    }
}
