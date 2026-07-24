using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BabyCheese.Lottie.UGUI;
using BabyCheese.Lottie.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Unity.Collections.LowLevel.Unsafe;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieRuntimeMorphTests
    {
        private const string RuntimePath = "Assets/__BabyCheeseRuntimeMorph.json";
        private const string StrokePath = "Assets/__BabyCheeseRuntimeStroke.json";
        private const string GradientPath = "Assets/__BabyCheeseRuntimeGradientMorph.json";
        private const string GradientOpacityPath =
            "Assets/__BabyCheeseRuntimeGradientOpacityMorph.json";
        private const string RadialGradientPath =
            "Assets/__BabyCheeseRuntimeRadialGradientMorph.json";
        private const string IntegerFrameFallbackPath =
            "Assets/__BabyCheeseIntegerFrameFallback.json";
        private const string SafeLpirPath = "Assets/__BabyCheeseSafeLpir.json";

        [TearDown]
        public void DeleteProbes()
        {
            Delete(RuntimePath);
            Delete(StrokePath);
            Delete(GradientPath);
            Delete(GradientOpacityPath);
            Delete(RadialGradientPath);
            Delete(IntegerFrameFallbackPath);
            Delete(SafeLpirPath);
        }

        [Test]
        public void MorphSectionIsDeterministicRoundTripsAndRejectsCorruption()
        {
            JObject root = JObject.Parse(PathMorphJson(false));
            LottieBakedMeshFrame[] frames = LottieMeshBaker.Bake(root, out _);
            byte[] first = LottieMorphIrWriter.Write(root, frames, out string firstDiagnostic);
            byte[] second = LottieMorphIrWriter.Write(root, frames, out string secondDiagnostic);

            CollectionAssert.AreEqual(first, second);
            Assert.That(firstDiagnostic, Is.EqualTo(secondDiagnostic));
            StringAssert.Contains("runtime tessellation encoded", firstDiagnostic.ToLowerInvariant());
            Assert.That(
                LottieMorphIr.TryReadHeader(first, out LottieMorphIrHeader morph, out string morphError),
                Is.True,
                morphError);
            Assert.That(morph.IsPathAnimated, Is.True);
            Assert.That(morph.ControlPointCount, Is.EqualTo(4));
            Assert.That(morph.HasFill, Is.True);
            Assert.That(morph.HasStroke, Is.False);

            byte[] baked = LottieBakedIrWriter.Write(frames, first);
            Assert.That(
                LottieBakedIr.TryReadHeader(baked, out _, out string bakedError),
                Is.True,
                bakedError);
            int morphOffset;
            using (var arena = new LottieGeometryArena(baked, LottiePropertyIrWriter.Write(root)))
            {
                Assert.That(arena.HasMorphIr, Is.True);
                Assert.That(arena.MorphHeader.TotalLength, Is.EqualTo(first.Length));
                morphOffset = arena.MorphDataOffset;
            }

            byte[] corrupt = (byte[])baked.Clone();
            corrupt[morphOffset] ^= 0x40;
            Assert.That(
                LottieBakedIr.TryReadHeader(corrupt, out _, out string error),
                Is.False);
            StringAssert.Contains("morph section", error);
        }

        [Test]
        public void PersistedMorphRecordsRemainUnmanaged()
        {
            Assert.That(UnsafeUtility.IsUnmanaged<LottieMorphIrHeader>(), Is.True);
            Assert.That(UnsafeUtility.IsUnmanaged<LottieMorphIrKeyframe>(), Is.True);
            Assert.That(UnsafeUtility.IsUnmanaged<LottieMorphIrControlPoint>(), Is.True);
        }

        [Test]
        public void TopologyChangeStaysOnBakedFallbackWithPreciseDiagnostic()
        {
            JObject root = JObject.Parse(PathMorphJson(true));
            LottieBakedMeshFrame[] frames = LottieMeshBaker.Bake(root, out _);

            byte[] morph = LottieMorphIrWriter.Write(root, frames, out string diagnostic);

            Assert.That(morph, Is.Empty);
            StringAssert.Contains("changes control-point topology", diagnostic);
            byte[] baked = LottieBakedIrWriter.Write(frames, morph);
            using var arena = new LottieGeometryArena(baked, LottiePropertyIrWriter.Write(root));
            Assert.That(arena.HasMorphIr, Is.False);
        }

        [Test]
        public void ImporterRunsMorphThroughDynamicMeshWithZeroSteadyStateGc()
        {
            LottieAsset asset = Import(RuntimePath, PathMorphJson(false));
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.PreferredRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(
                asset.NativeFeatures & LottieFeature.IntegerFrameBakedAnimation,
                Is.EqualTo(LottieFeature.None));
            StringAssert.Contains("Mesh:", asset.FeatureReport);
            StringAssert.Contains("runtime tessellation encoded", asset.ImportDiagnostic.ToLowerInvariant());

            var gameObject = new GameObject("Runtime morph probe");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                renderer.SeekFrame(10.25f);

                Mesh dynamicMesh = renderer.MeshFilter.sharedMesh;
                Assert.That(dynamicMesh, Is.Not.Null);
                StringAssert.Contains("Runtime Managed Morph", dynamicMesh.name);
                Assert.That(dynamicMesh.GetSubMesh(0).vertexCount, Is.GreaterThan(0));
                Assert.That(dynamicMesh.GetIndexCount(0), Is.GreaterThan(0));
                var properties = new MaterialPropertyBlock();
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Assert.That(properties.GetFloat("_LottieUseFrameSelection"), Is.Zero);

                for (var index = 0; index < 4; index++)
                    renderer.SeekFrame(10.25f + (index & 1) * 0.5f);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (var index = 0; index < 64; index++)
                    renderer.SeekFrame(10.25f + (index & 1) * 0.5f);
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.That(renderer.MeshFilter.sharedMesh, Is.SameAs(dynamicMesh));

                AssertDynamicBoundsMatchesBakedFrame(asset, renderer, 10f, 0);
                AssertDynamicBoundsMatchesBakedFrame(asset, renderer, 11f, 1);
                LottieGcAccounting.AssertZeroAllocations(
                    allocated,
                    "Runtime path interpolation, tessellation, repaint, or mesh upload allocated managed memory.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void CanvasMorphUsesReusableUInt16ChunksWithZeroSteadyStateGc()
        {
            LottieAsset asset = Import(RuntimePath, PathMorphJson(false));
            var canvasObject = new GameObject("Runtime morph Canvas", typeof(Canvas));
            var graphicObject = new GameObject(
                "Runtime morph Graphic",
                typeof(RectTransform),
                typeof(CanvasRenderer));
            try
            {
                graphicObject.transform.SetParent(canvasObject.transform, false);
                var graphic = graphicObject.AddComponent<LottieGraphic>();
                graphic.BackendPreference = LottieBackendPreference.Managed;
                graphic.Asset = asset;
                graphic.SeekFrame(10.25f);
                Assert.That(graphic.HasMorphStagingMesh, Is.True);
                Assert.That(graphic.HasSharedFrameMesh, Is.False);

                var chunk = graphic.GetComponentInChildren<LottieCanvasChunkGraphic>(true);
                Assert.That(chunk, Is.Not.Null);
                Assert.That(chunk.DirectMesh.indexFormat, Is.EqualTo(IndexFormat.UInt16));
                Assert.That(chunk.DirectMesh.GetSubMesh(0).vertexCount, Is.GreaterThan(0));
                for (var index = 0; index < 4; index++)
                    graphic.SeekFrame(10.25f + (index & 1) * 0.5f);

                int vertexUploadsBefore = graphic.VertexUploadCount;
                long vertexBytesBefore = graphic.VertexUploadBytes;
                int indexUploadsBefore = graphic.IndexUploadCount;
                int submissionsBefore = graphic.MeshSubmissionCount;
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (var index = 0; index < 64; index++)
                    graphic.SeekFrame(10.25f + (index & 1) * 0.5f);
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                int vertexUploadDelta = graphic.VertexUploadCount - vertexUploadsBefore;
                long vertexByteDelta = graphic.VertexUploadBytes - vertexBytesBefore;
                int indexUploadDelta = graphic.IndexUploadCount - indexUploadsBefore;
                int submissionDelta = graphic.MeshSubmissionCount - submissionsBefore;
                Assert.That(vertexUploadDelta, Is.EqualTo(64));
                Assert.That(
                    vertexByteDelta,
                    Is.EqualTo((long)chunk.DirectMesh.GetSubMesh(0).vertexCount * 36L * 64L));
                Assert.That(
                    indexUploadDelta,
                    Is.Zero,
                    "An unchanged morph topology re-uploaded its Canvas index buffer.");
                Assert.That(
                    submissionDelta,
                    Is.EqualTo(64),
                    "Each changed dynamic buffer must be submitted to CanvasRenderer exactly once.");
                LottieGcAccounting.AssertZeroAllocations(
                    allocated,
                    "Canvas morph evaluation, conversion, and SetMesh allocated managed memory.");
                Debug.Log(
                    $"UGUI_TASK7_MORPH changes=64;vertex_uploads={vertexUploadDelta};" +
                    $"vertex_bytes={vertexByteDelta};index_uploads={indexUploadDelta};" +
                    $"setmesh={submissionDelta};gc={allocated}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvasObject);
            }
        }

        [Test]
        public void ImporterRoutesUnhandledSubframeGeometryAndNamesIntegerFrameFallback()
        {
            LottieAsset asset = Import(IntegerFrameFallbackPath, AnimatedRectangleJson());

            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.PreferredRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(
                asset.NativeFeatures & LottieFeature.IntegerFrameBakedAnimation,
                Is.EqualTo(LottieFeature.IntegerFrameBakedAnimation));
            Assert.That(asset.LayerRoutes.Length, Is.EqualTo(1));
            Assert.That(asset.LayerRoutes[0].RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(
                asset.LayerRoutes[0].Features & LottieFeature.IntegerFrameBakedAnimation,
                Is.EqualTo(LottieFeature.IntegerFrameBakedAnimation));
            StringAssert.Contains(
                "animation requiring integer-frame baked sampling",
                asset.FeatureReport);
            StringAssert.Contains("integer-frame baked sampling", asset.ImportDiagnostic);
            StringAssert.Contains("$/layers/0/shapes/0/s", asset.ImportDiagnostic);

            var gameObject = new GameObject("Integer-frame fallback probe");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                var properties = new MaterialPropertyBlock();

                renderer.SeekFrame(10.5f);
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Assert.That(properties.GetFloat("_LottieFrame"), Is.Zero);

                renderer.SeekFrame(11f);
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Assert.That(properties.GetFloat("_LottieFrame"), Is.EqualTo(1f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ImporterKeepsProvenLayerTransformOpacityAndUniformColorOnMesh()
        {
            LottieAsset asset = Import(SafeLpirPath, SafeLpirJson());

            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.PreferredRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(
                asset.NativeFeatures & LottieFeature.IntegerFrameBakedAnimation,
                Is.EqualTo(LottieFeature.None));
            Assert.That(asset.LayerRoutes.Length, Is.EqualTo(1));
            Assert.That(asset.LayerRoutes[0].RenderPath, Is.EqualTo(RenderPath.Mesh));
            StringAssert.DoesNotContain("integer-frame baked sampling", asset.ImportDiagnostic);
        }

        [Test]
        public void AnimatedStrokeWidthTrimAndDashesUseBoundedRuntimeLane()
        {
            LottieAsset asset = Import(StrokePath, StrokeTrimDashJson());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                Assert.That(arena.HasMorphIr, Is.True);
                Assert.That(arena.MorphHeader.IsPathAnimated, Is.False);
                Assert.That(arena.MorphHeader.HasStroke, Is.True);
                Assert.That(arena.MorphHeader.HasTrim, Is.True);
                Assert.That(arena.MorphHeader.HasDashes, Is.True);
                Assert.That(arena.MorphHeader.DashPropertyCount, Is.EqualTo(2));
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }

            var gameObject = new GameObject("Runtime stroke probe");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                renderer.SeekFrame(10.5f);
                Assert.That(
                    renderer.MeshFilter.sharedMesh.GetSubMesh(0).vertexCount,
                    Is.GreaterThan(0));
                Assert.That(renderer.MeshFilter.sharedMesh.GetIndexCount(0), Is.GreaterThan(0));
                var properties = new MaterialPropertyBlock();
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Assert.That(properties.GetFloat("_LottieUseFrameSelection"), Is.Zero);
                AssertDynamicBoundsMatchesBakedFrame(asset, renderer, 10f, 0);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void AnimatedPathWithStaticGradientUsesSharedAtlasSelector()
        {
            LottieAsset asset = Import(GradientPath, GradientMorphJson());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                Assert.That(arena.HasMorphIr, Is.True);
                Assert.That(arena.MorphHeader.FillUsesGradient, Is.True);
                Assert.That(arena.MorphHeader.FillGradientSelector, Is.GreaterThan(0));
                Assert.That(arena.Header.GradientCount, Is.EqualTo(1));
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }

            var gameObject = new GameObject("Runtime gradient morph probe");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                renderer.SeekFrame(10.5f);
                Assert.That(
                    renderer.MeshFilter.sharedMesh.GetSubMesh(0).vertexCount,
                    Is.GreaterThan(0));
                Assert.That(
                    renderer.MeshRenderer.sharedMaterial.GetTexture("_LottieGradientAtlas"),
                    Is.Not.Null);
                var properties = new MaterialPropertyBlock();
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Assert.That(properties.GetFloat("_LottieUseFrameSelection"), Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void AnimatedGradientOpacityUsesDynamicVertexAlphaFromOpaqueBaseline()
        {
            const string opacity =
                "{\"a\":1,\"k\":[{\"t\":10,\"s\":[100],\"e\":[25]}," +
                "{\"t\":11,\"s\":[25]}]}";
            LottieAsset asset = Import(
                GradientOpacityPath,
                GradientMorphJson(opacity));
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);

            var gameObject = new GameObject("Runtime gradient opacity probe");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;

                renderer.SeekFrame(10f);
                Mesh mesh = renderer.MeshFilter.sharedMesh;
                byte opaque = FirstActualVertexAlpha(mesh);
                var owners = new List<Vector4>(mesh.vertexCount);
                mesh.GetUVs(2, owners);
                Assert.That(owners[0].x, Is.EqualTo(-2f));
                renderer.SeekFrame(11f);
                byte faded = FirstActualVertexAlpha(renderer.MeshFilter.sharedMesh);

                Assert.That(opaque, Is.EqualTo(255));
                Assert.That(faded, Is.InRange(63, 64));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void GradientMorphWithNonOpaqueBaselineUsesPreciseBakedFallback()
        {
            JObject root = JObject.Parse(
                GradientMorphJson("{\"a\":0,\"k\":50}"));
            LottieBakedMeshFrame[] frames = LottieMeshBaker.Bake(root, out _);

            byte[] morph = LottieMorphIrWriter.Write(root, frames, out string diagnostic);

            Assert.That(morph, Is.Empty);
            StringAssert.Contains("begin at 100% at composition in", diagnostic);
        }

        [Test]
        public void DiagonalRadialGradientUsesTheBakedRadiusFormula()
        {
            LottieAsset asset = Import(
                RadialGradientPath,
                GradientMorphJson(
                    gradientType: 2,
                    startProperty: "{\"a\":0,\"k\":[10,10]}",
                    endProperty: "{\"a\":0,\"k\":[22,18]}"));
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);

            var gameObject = new GameObject("Runtime radial gradient probe");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                renderer.SeekFrame(10f);

                Mesh mesh = renderer.MeshFilter.sharedMesh;
                var coordinates = new List<Vector2>(mesh.vertexCount);
                mesh.GetUVs(3, coordinates);
                const float expected = -2f / 15f;
                Assert.That(coordinates[0].x, Is.EqualTo(expected).Within(0.000001f));
                Assert.That(coordinates[0].y, Is.EqualTo(expected).Within(0.000001f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void BoundedMetadataViolationsUsePreciseBakedFallbacks()
        {
            AssertMorphFallback(
                PathMorphJson(false).Replace(
                    "\"p\":{\"a\":0,\"k\":[0,0]}",
                    "\"p\":17"),
                "animated or malformed affine transform");
            AssertMorphFallback(
                StrokeTrimDashJson().Replace("\"m\":1", "\"m\":3"),
                "multiple-shape mode is invalid");
            AssertMorphFallback(
                StrokeTrimDashJson().Replace(
                    "{\"n\":\"d\"",
                    "{\"n\":\"g\""),
                "'d' is required");
            AssertMorphFallback(
                PathMorphJson(false).Replace(
                    "{\"ty\":\"fl\"",
                    "{\"ty\":\"fl\",\"bm\":1"),
                "fill blend mode");
            AssertMorphFallback(
                GradientMorphJson(
                    gradientType: 2,
                    startProperty: "{\"a\":0,\"k\":[10,10]}",
                    endProperty:
                        "{\"a\":1,\"k\":[{\"t\":10,\"s\":[22,18]," +
                        "\"e\":[26,20]},{\"t\":11,\"s\":[26,20]}]}",
                    highlightFields:
                        "\"h\":{\"a\":0,\"k\":50}," +
                        "\"a\":{\"a\":0,\"k\":0},"),
                "frame-varying focal clamp");
        }

        private static LottieAsset Import(string path, string json)
        {
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes(json));
            AssetDatabase.ImportAsset(
                path,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(path);
            Assert.That(asset, Is.Not.Null);
            return asset;
        }

        private static void AssertMorphFallback(string json, string expectedDiagnostic)
        {
            JObject root = JObject.Parse(json);
            LottieBakedMeshFrame[] frames = LottieMeshBaker.Bake(root, out _);
            byte[] morph = LottieMorphIrWriter.Write(root, frames, out string diagnostic);
            Assert.That(morph, Is.Empty);
            StringAssert.Contains(expectedDiagnostic, diagnostic);
        }

        private static void AssertDynamicBoundsMatchesBakedFrame(
            LottieAsset asset,
            LottieRenderer renderer,
            float frame,
            int bakedFrameIndex)
        {
            renderer.SeekFrame(frame);
            Mesh mesh = renderer.MeshFilter.sharedMesh;
            SubMeshDescriptor subMesh = mesh.GetSubMesh(0);
            Assert.That(subMesh.vertexCount, Is.GreaterThan(0));
            var positions = new List<Vector3>(mesh.vertexCount);
            mesh.GetVertices(positions);
            Bounds dynamicBounds = BoundsFrom(
                positions,
                subMesh.firstVertex,
                subMesh.vertexCount);

            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                LottieBakedIrFrame baked = LottieBakedIr.ReadFrame(
                    arena.Bytes,
                    arena.Header,
                    bakedFrameIndex);
                var bakedPositions = new List<Vector3>(baked.VertexCount);
                int source = arena.Header.VertexDataOffset + baked.VertexByteOffset;
                for (var index = 0; index < baked.VertexCount; index++)
                {
                    int offset = source + index * LottieBakedIr.PackedVertexStride;
                    short x = LottieBakedIr.ReadInt16(arena.Bytes, offset);
                    short y = LottieBakedIr.ReadInt16(arena.Bytes, offset + 2);
                    bakedPositions.Add(new Vector3(
                        arena.Header.PositionCenter.x +
                        arena.Header.PositionExtent.x * (x / 32767f),
                        arena.Header.PositionCenter.y +
                        arena.Header.PositionExtent.y * (y / 32767f),
                        0f));
                }
                Bounds bakedBounds = BoundsFrom(bakedPositions, 0, bakedPositions.Count);
                float tolerance = Mathf.Max(
                    0.001f,
                    Mathf.Max(
                        arena.Header.PositionExtent.x,
                        arena.Header.PositionExtent.y) / 32767f + 0.0001f);
                Assert.That(dynamicBounds.center.x, Is.EqualTo(bakedBounds.center.x).Within(tolerance));
                Assert.That(dynamicBounds.center.y, Is.EqualTo(bakedBounds.center.y).Within(tolerance));
                Assert.That(dynamicBounds.extents.x, Is.EqualTo(bakedBounds.extents.x).Within(tolerance));
                Assert.That(dynamicBounds.extents.y, Is.EqualTo(bakedBounds.extents.y).Within(tolerance));
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }
        }

        private static Bounds BoundsFrom(List<Vector3> positions, int start, int count)
        {
            var bounds = new Bounds(positions[start], Vector3.zero);
            for (var index = 1; index < count; index++)
                bounds.Encapsulate(positions[start + index]);
            return bounds;
        }

        private static byte FirstActualVertexAlpha(Mesh mesh)
        {
            Assert.That(mesh, Is.Not.Null);
            Assert.That(mesh.GetSubMesh(0).vertexCount, Is.GreaterThan(0));
            var colors = new List<Color32>(mesh.vertexCount);
            mesh.GetColors(colors);
            return colors[0].a;
        }

        private static void Delete(string path)
        {
            if (File.Exists(path))
                AssetDatabase.DeleteAsset(path);
        }

        private static string PathMorphJson(bool changeTopology)
        {
            const string first =
                "{\"v\":[[8,8],[24,8],[24,24],[8,24]]," +
                "\"i\":[[0,0],[0,0],[0,0],[0,0]]," +
                "\"o\":[[0,0],[0,0],[0,0],[0,0]],\"c\":true}";
            string second = changeTopology
                ? "{\"v\":[[6,8],[26,8],[16,24]]," +
                  "\"i\":[[0,0],[0,0],[0,0]]," +
                  "\"o\":[[0,0],[0,0],[0,0]],\"c\":true}"
                : "{\"v\":[[6,8],[26,8],[22,24],[10,24]]," +
                  "\"i\":[[0,0],[0,0],[0,0],[0,0]]," +
                  "\"o\":[[0,0],[0,0],[0,0],[0,0]],\"c\":true}";
            return ShapePrefix() +
                   "\"shapes\":[{\"ty\":\"sh\",\"ks\":{\"a\":1,\"k\":[" +
                   "{\"t\":10,\"s\":[" + first + "],\"e\":[" + second + "]," +
                   "\"o\":{\"x\":[0.333333],\"y\":[0.333333]}," +
                   "\"i\":{\"x\":[0.666667],\"y\":[0.666667]}}," +
                   "{\"t\":11,\"s\":[" + second + "]}]}}," +
                   SolidRedFill() + "]}]}";
        }

        private static string StrokeTrimDashJson()
        {
            const string path =
                "{\"v\":[[4,16],[28,16]],\"i\":[[0,0],[0,0]]," +
                "\"o\":[[0,0],[0,0]],\"c\":false}";
            return ShapePrefix() +
                   "\"shapes\":[{\"ty\":\"sh\",\"ks\":{\"a\":0,\"k\":" + path + "}}," +
                   "{\"ty\":\"st\",\"c\":{\"a\":0,\"k\":[0,0,1,1]}," +
                   "\"o\":{\"a\":0,\"k\":100},\"w\":{\"a\":1,\"k\":[" +
                   "{\"t\":10,\"s\":[2],\"e\":[4]},{\"t\":11,\"s\":[4]}]}," +
                   "\"lc\":2,\"lj\":2,\"d\":[" +
                   "{\"n\":\"d\",\"v\":{\"a\":0,\"k\":4}}," +
                   "{\"n\":\"g\",\"v\":{\"a\":0,\"k\":2}}," +
                   "{\"n\":\"o\",\"v\":{\"a\":0,\"k\":-1}}]}," +
                   "{\"ty\":\"tm\",\"s\":{\"a\":0,\"k\":0}," +
                   "\"e\":{\"a\":0,\"k\":75},\"o\":{\"a\":0,\"k\":0},\"m\":1}]}]}";
        }

        private static string GradientMorphJson(
            string opacity = "{\"a\":0,\"k\":100}",
            int gradientType = 1,
            string startProperty = "{\"a\":0,\"k\":[8,16]}",
            string endProperty = "{\"a\":0,\"k\":[24,16]}",
            string highlightFields = "")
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
                   "{\"ty\":\"gf\",\"o\":" + opacity + ",\"r\":1,\"t\":" +
                   gradientType + ",\"s\":" + startProperty + ",\"e\":" + endProperty + "," +
                   highlightFields +
                   "\"g\":{\"p\":2,\"k\":{\"a\":0,\"k\":[0,1,0,0,1,0,0,1]}}}]}]}";
        }

        private static string ShapePrefix()
        {
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":10,\"op\":12,\"w\":32,\"h\":32," +
                   "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":10,\"op\":12,\"st\":0," +
                   "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[0,0]}," +
                   "\"s\":{\"a\":0,\"k\":[100,100]}," +
                   "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}},";
        }

        private static string SolidRedFill()
        {
            return "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                   "\"o\":{\"a\":0,\"k\":100},\"r\":1}";
        }

        private static string AnimatedRectangleJson()
        {
            return ShapePrefix() +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                   "\"s\":{\"a\":1,\"k\":[{\"t\":10,\"s\":[8,8],\"e\":[24,24]}," +
                   "{\"t\":11,\"s\":[24,24]}]},\"r\":{\"a\":0,\"k\":0}}," +
                   SolidRedFill() + "]}]}";
        }

        private static string SafeLpirJson()
        {
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":10,\"op\":12,\"w\":32,\"h\":32," +
                   "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":10,\"op\":12,\"st\":0," +
                   "\"ks\":{\"p\":{\"a\":1,\"k\":[{\"t\":10,\"s\":[0,0]," +
                   "\"e\":[8,0]},{\"t\":11,\"s\":[8,0]}]}," +
                   "\"o\":{\"a\":1,\"k\":[{\"t\":10,\"s\":[100],\"e\":[75]}," +
                   "{\"t\":11,\"s\":[75]}]}},\"shapes\":[{" +
                   "\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                   "\"s\":{\"a\":0,\"k\":[12,12]},\"r\":{\"a\":0,\"k\":0}}," +
                   "{\"ty\":\"fl\",\"c\":{\"a\":1,\"k\":[{\"t\":10," +
                   "\"s\":[1,0,0,1],\"e\":[0,0,1,1]},{\"t\":11," +
                   "\"s\":[0,0,1,1]}]},\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
        }
    }
}
