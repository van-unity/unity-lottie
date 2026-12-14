using System;
using System.IO;
using System.Text;
using BabyCheese.Lottie.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using Unity.Mathematics;
using UnityEngine;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieManagedFeatureTests
    {
        private const string ProbePath = "Assets/__BabyCheeseLottieManagedFeatureProbe.json";

        [TearDown]
        public void TearDown()
        {
            if (!File.Exists(ProbePath))
                return;
            AssetDatabase.ClearImporterOverride(ProbePath);
            AssetDatabase.DeleteAsset(ProbePath);
        }

        [Test]
        public void GradientEvenOddCompoundFillUsesTessellatorAndPreservesHole()
        {
            string shapes =
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[100,100]}," +
                "\"s\":{\"a\":0,\"k\":[160,160]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[100,100]}," +
                "\"s\":{\"a\":0,\"k\":[60,60]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"gf\",\"o\":{\"a\":0,\"k\":100},\"r\":2,\"t\":1," +
                "\"s\":{\"a\":0,\"k\":[20,100]},\"e\":{\"a\":0,\"k\":[180,100]}," +
                "\"g\":{\"p\":2,\"k\":{\"a\":0,\"k\":[0,1,0,0,1,0,0,1]}}}," +
                IdentityShapeTransform;

            LottieAsset asset = Import(Composition("Gradient hole", 1, shapes));

            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.PreferredRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(asset.ImportDiagnostic, Is.Empty);
            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 0);
                Assert.That(frame.VertexCount, Is.GreaterThanOrEqualTo(8));
                Assert.That(frame.IndexCount, Is.GreaterThanOrEqualTo(24));

                byte minimumRed = byte.MaxValue;
                byte maximumBlue = byte.MinValue;
                for (var vertexIndex = 0; vertexIndex < frame.VertexCount; vertexIndex++)
                {
                    int colorOffset = arena.Header.VertexDataOffset + frame.VertexByteOffset +
                                      vertexIndex * LottieBakedIr.PackedVertexStride + 4;
                    minimumRed = Math.Min(minimumRed, arena.Bytes[colorOffset]);
                    maximumBlue = Math.Max(maximumBlue, arena.Bytes[colorOffset + 2]);
                }
                Assert.That(minimumRed, Is.LessThan(64));
                Assert.That(maximumBlue, Is.GreaterThan(192));

                for (var indexOffset = 0; indexOffset < frame.IndexCount; indexOffset += 3)
                {
                    Vector2 first = DecodePosition(
                        arena,
                        frame,
                        ReadIndex(arena, frame, indexOffset));
                    Vector2 second = DecodePosition(
                        arena,
                        frame,
                        ReadIndex(arena, frame, indexOffset + 1));
                    Vector2 third = DecodePosition(
                        arena,
                        frame,
                        ReadIndex(arena, frame, indexOffset + 2));
                    Vector2 centroid = (first + second + third) / 3f;
                    Assert.That(
                        Mathf.Abs(centroid.x) < 0.2f && Mathf.Abs(centroid.y) < 0.2f,
                        Is.False,
                        "Even-odd tessellation emitted a triangle through the inner contour.");
                }
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }
        }

        [Test]
        public void DegenerateRadialGradientUsesFirstStopWithFiniteZeroCoordinates()
        {
            string shapes =
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[100,100]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"gf\",\"o\":{\"a\":0,\"k\":100},\"r\":1,\"t\":2," +
                "\"s\":{\"a\":0,\"k\":[80,90]},\"e\":{\"a\":0,\"k\":[80,90]}," +
                "\"h\":{\"a\":0,\"k\":80},\"a\":{\"a\":0,\"k\":45}," +
                "\"g\":{\"p\":2,\"k\":{\"a\":0,\"k\":[" +
                "0,0.2509804,0.3764706,0.5019608,1,0.8,0.7,0.6]}}}," +
                IdentityShapeTransform;

            LottieAsset asset = Import(Composition("Degenerate radial", 1, shapes));
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                Assert.That(arena.Header.GradientCount, Is.EqualTo(1));
                LottieBakedIrGradient gradient = LottieBakedIr.ReadGradient(
                    arena.Bytes,
                    arena.Header,
                    0);
                Assert.That(gradient.FocalPoint, Is.EqualTo(float2.zero));
                LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(
                    arena.Bytes,
                    arena.Header,
                    0);
                for (var vertexIndex = 0; vertexIndex < frame.VertexCount; vertexIndex++)
                {
                    int offset = arena.Header.VertexDataOffset + frame.VertexByteOffset +
                                 vertexIndex * LottieBakedIr.PackedVertexStride;
                    Assert.That(LottieBakedIr.ReadSingle(arena.Bytes, offset + 12), Is.Zero);
                    Assert.That(LottieBakedIr.ReadSingle(arena.Bytes, offset + 16), Is.Zero);
                    Assert.That(LottieBakedIr.ReadInt32(arena.Bytes, offset + 20), Is.EqualTo(-1));
                    Assert.That(arena.Bytes[offset + 4], Is.EqualTo(64).Within(1));
                    Assert.That(arena.Bytes[offset + 5], Is.EqualTo(96).Within(1));
                    Assert.That(arena.Bytes[offset + 6], Is.EqualTo(128).Within(1));
                }
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }
        }

        [Test]
        public void TrimmedDashedRoundStrokeBakesOnlyTheSelectedArc()
        {
            string shapes =
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[100,100]}," +
                "\"s\":{\"a\":0,\"k\":[160,100]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"st\",\"c\":{\"a\":0,\"k\":[1,0.2,0.1,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"w\":{\"a\":0,\"k\":8}," +
                "\"lc\":2,\"lj\":2,\"ml2\":{\"a\":0,\"k\":4},\"d\":[" +
                "{\"n\":\"d\",\"v\":{\"a\":0,\"k\":12}}," +
                "{\"n\":\"g\",\"v\":{\"a\":0,\"k\":6}}," +
                "{\"n\":\"o\",\"v\":{\"a\":0,\"k\":3}}]}," +
                "{\"ty\":\"tm\",\"s\":{\"a\":0,\"k\":0}," +
                "\"e\":{\"a\":0,\"k\":35},\"o\":{\"a\":0,\"k\":0},\"m\":1}," +
                IdentityShapeTransform;

            LottieAsset asset = Import(Composition("Trimmed dashed stroke", 1, shapes));

            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.PreferredRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(asset.NativeFeatures, Is.EqualTo(LottieFeature.None));
            Assert.That(asset.ImportDiagnostic, Is.Empty);
            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 0);
                Assert.That(frame.VertexCount, Is.GreaterThan(20));
                Assert.That(frame.IndexCount, Is.GreaterThan(30));
                Assert.That(frame.Bounds.size.x, Is.GreaterThan(1.5f));
                Assert.That(frame.Bounds.size.y, Is.LessThan(0.6f));
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }
        }

        [Test]
        public void AnimatedRoundedFractionalPolystarRetainsManagedBakedGeometryAndRoutesNative()
        {
            string shapes =
                "{\"ty\":\"sr\",\"sy\":1,\"p\":{\"a\":0,\"k\":[100,100]}," +
                "\"pt\":{\"a\":0,\"k\":3.5},\"r\":{\"a\":0,\"k\":0}," +
                "\"or\":{\"a\":0,\"k\":80},\"ir\":{\"a\":0,\"k\":35}," +
                "\"os\":{\"a\":1,\"k\":[{\"t\":0,\"s\":[0],\"e\":[80]}," +
                "{\"t\":1,\"s\":[80]}]},\"is\":{\"a\":0,\"k\":50}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[0.1,0.8,0.3,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}," +
                IdentityShapeTransform;

            LottieAsset asset = Import(Composition("Rounded polystar", 2, shapes));

            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.PreferredRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(
                asset.NativeFeatures,
                Is.EqualTo(LottieFeature.IntegerFrameBakedAnimation));
            Assert.That(asset.LayerRoutes.Length, Is.EqualTo(1));
            Assert.That(asset.LayerRoutes[0].RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(
                asset.LayerRoutes[0].Features,
                Is.EqualTo(LottieFeature.IntegerFrameBakedAnimation));
            StringAssert.Contains("integer-frame baked sampling", asset.ImportDiagnostic);
            StringAssert.Contains("$/layers/0/shapes/0/os", asset.ImportDiagnostic);
            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                LottieBakedIrFrame sharp = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 0);
                LottieBakedIrFrame rounded = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 1);
                Assert.That(sharp.VertexCount, Is.GreaterThanOrEqualTo(7));
                Assert.That(rounded.VertexCount, Is.GreaterThan(sharp.VertexCount + 10));
                Assert.That(rounded.IndexCount, Is.GreaterThan(sharp.IndexCount));
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }
        }

        [Test]
        public void ManagedBakeRejectsAdversarialPolystarAndFrameRangeBeforeLargeAllocation()
        {
            string polystar =
                "{\"ty\":\"sr\",\"sy\":1,\"p\":{\"a\":0,\"k\":[32,32]}," +
                "\"pt\":{\"a\":0,\"k\":100000000},\"r\":{\"a\":0,\"k\":0}," +
                "\"or\":{\"a\":0,\"k\":20},\"ir\":{\"a\":0,\"k\":10}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,1,1,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}," +
                IdentityShapeTransform;
            FormatException pointsError = Assert.Throws<FormatException>(() =>
                LottieMeshBaker.Bake(
                    JObject.Parse(Composition("Adversarial polystar", 1, polystar)),
                    out _));
            StringAssert.Contains("at most 4096 points", pointsError.Message);

            var excessiveFrames = JObject.Parse(
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":10001," +
                "\"w\":1,\"h\":1,\"layers\":[]}");
            FormatException framesError = Assert.Throws<FormatException>(() =>
                LottieMeshBaker.Bake(excessiveFrames, out _));
            StringAssert.Contains("1 through 10000 source frames", framesError.Message);
        }

        [Test]
        public void AlphaShapeTrackMatteClipsManagedFallbackGeometry()
        {
            string matteShapes =
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[100,100]}," +
                "\"s\":{\"a\":0,\"k\":[80,80]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,1,1,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}," +
                IdentityShapeTransform;
            string contentShapes =
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[100,100]}," +
                "\"s\":{\"a\":0,\"k\":[160,160]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}," +
                IdentityShapeTransform;
            string json =
                "{\"v\":\"5.12.1\",\"nm\":\"Alpha matte\",\"fr\":30," +
                "\"ip\":0,\"op\":1,\"w\":200,\"h\":200,\"layers\":[" +
                ShapeLayer(1, "\"td\":1,", matteShapes) + "," +
                ShapeLayer(2, "\"tt\":1,", contentShapes) + "]}";

            LottieAsset asset = Import(json);

            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.PreferredRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(asset.NativeFeatures, Is.EqualTo(LottieFeature.TrackMattes));
            StringAssert.Contains("baked alpha shape track-matte", asset.ImportDiagnostic);
            StringAssert.DoesNotContain("skips parity compositing", asset.ImportDiagnostic);
            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 0);
                Assert.That(frame.VertexCount, Is.GreaterThanOrEqualTo(4));
                Assert.That(frame.IndexCount, Is.GreaterThanOrEqualTo(6));
                Assert.That(frame.Bounds.size.x, Is.EqualTo(0.8f).Within(0.001f));
                Assert.That(frame.Bounds.size.y, Is.EqualTo(0.8f).Within(0.001f));
                for (var vertexIndex = 0; vertexIndex < frame.VertexCount; vertexIndex++)
                {
                    int colorOffset = arena.Header.VertexDataOffset + frame.VertexByteOffset +
                                      vertexIndex * LottieBakedIr.PackedVertexStride + 4;
                    Assert.That(arena.Bytes[colorOffset], Is.EqualTo(byte.MaxValue));
                    Assert.That(arena.Bytes[colorOffset + 1], Is.Zero);
                    Assert.That(arena.Bytes[colorOffset + 2], Is.Zero);
                    Assert.That(arena.Bytes[colorOffset + 3], Is.EqualTo(byte.MaxValue));
                }
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }
        }

        [Test]
        public void LayerStartAndStretchDoNotShiftLayerTransformKeyframes()
        {
            string shapes =
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":1,\"k\":[{" +
                "\"t\":0,\"s\":[20,20],\"o\":{\"x\":0.333,\"y\":0}," +
                "\"i\":{\"x\":0.667,\"y\":1}},{\"t\":1,\"s\":[40,20]}]}," +
                "\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}," +
                IdentityShapeTransform;
            string json =
                "{\"v\":\"5.12.1\",\"nm\":\"Layer transform time\",\"fr\":30," +
                "\"ip\":0,\"op\":2,\"w\":200,\"h\":200,\"layers\":[{" +
                "\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2,\"st\":-10,\"sr\":2," +
                "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"p\":{\"a\":1,\"k\":[{" +
                "\"t\":0,\"s\":[0,0],\"o\":{\"x\":0.333,\"y\":0}," +
                "\"i\":{\"x\":0.667,\"y\":1}},{\"t\":1,\"s\":[100,0]}]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}," +
                "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}," +
                "\"shapes\":[" + shapes + "]}]}";

            LottieAsset asset = Import(json);

            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                LottieBakedIrFrame first = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 0);
                LottieBakedIrFrame second = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 1);
                Assert.That(first.VertexCount, Is.GreaterThan(0));
                Assert.That(second.VertexCount, Is.GreaterThan(0));
                Assert.That(
                    second.Bounds.center.x - first.Bounds.center.x,
                    Is.EqualTo(1f).Within(0.001f),
                    "Layer st/sr must not offset the layer transform timeline.");
                Assert.That(first.Bounds.size.x, Is.EqualTo(0.2f).Within(0.001f));
                Assert.That(second.Bounds.size.x, Is.EqualTo(0.4f).Within(0.001f));
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }
        }

        [Test]
        public void ModernNextStartValueOverridesDeprecatedSegmentEndValue()
        {
            string shapes =
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[100,100]}," +
                "\"s\":{\"a\":1,\"k\":[{" +
                "\"t\":0,\"s\":[20,20],\"e\":[100,20]," +
                "\"o\":{\"x\":0.3333333,\"y\":0.3333333}," +
                "\"i\":{\"x\":0.6666667,\"y\":0.6666667}},{" +
                "\"t\":2,\"s\":[40,20]}]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}," +
                IdentityShapeTransform;

            LottieAsset asset = Import(Composition("Modern keyframe endpoint", 3, shapes));

            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                LottieBakedIrFrame first = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 0);
                LottieBakedIrFrame middle = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 1);
                LottieBakedIrFrame final = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 2);
                Assert.That(first.Bounds.size.x, Is.EqualTo(0.2f).Within(0.001f));
                Assert.That(middle.Bounds.size.x, Is.EqualTo(0.3f).Within(0.001f));
                Assert.That(final.Bounds.size.x, Is.EqualTo(0.4f).Within(0.001f));
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }
        }

        [Test]
        public void LegacyFinalKeyframeWithoutStartValueUsesPreviousEndValue()
        {
            string shapes =
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[100,100]}," +
                "\"s\":{\"a\":1,\"k\":[{" +
                "\"t\":0,\"s\":[20,20],\"e\":[40,20]," +
                "\"o\":{\"x\":0.3333333,\"y\":0.3333333}," +
                "\"i\":{\"x\":0.6666667,\"y\":0.6666667}},{\"t\":2}]}," +
                "\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}," +
                IdentityShapeTransform;

            LottieAsset asset = Import(Composition("Legacy keyframe endpoint", 3, shapes));

            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                LottieBakedIrFrame final = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 2);
                Assert.That(final.Bounds.size.x, Is.EqualTo(0.4f).Within(0.001f));
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }
        }

        private static LottieAsset Import(string json)
        {
            File.WriteAllText(ProbePath, json, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(
                ProbePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(ProbePath);
            Assert.That(asset, Is.Not.Null);
            return asset;
        }

        private static string Composition(string name, int frameCount, string shapes)
        {
            return "{\"v\":\"5.12.1\",\"nm\":\"" + name +
                   "\",\"fr\":30,\"ip\":0,\"op\":" + frameCount +
                   ",\"w\":200,\"h\":200,\"layers\":[{" +
                   "\"ty\":4,\"ind\":1,\"ip\":0,\"op\":" + frameCount +
                   ",\"st\":0,\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[0,0]},\"s\":{\"a\":0,\"k\":[100,100]}," +
                   "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}," +
                   "\"shapes\":[" + shapes + "]}]}";
        }

        private static string ShapeLayer(int index, string matteProperty, string shapes)
        {
            return "{\"ty\":4,\"ind\":" + index + ",\"ip\":0,\"op\":1," +
                   matteProperty +
                   "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[0,0]},\"s\":{\"a\":0,\"k\":[100,100]}," +
                   "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}," +
                   "\"shapes\":[" + shapes + "]}";
        }

        private static int ReadIndex(
            LottieGeometryArena arena,
            LottieBakedIrFrame frame,
            int elementIndex)
        {
            int offset = arena.Header.IndexDataOffset + frame.IndexByteOffset +
                         elementIndex * sizeof(uint);
            return checked((int)LottieBakedIr.ReadUInt32(arena.Bytes, offset));
        }

        private static Vector2 DecodePosition(
            LottieGeometryArena arena,
            LottieBakedIrFrame frame,
            int vertexIndex)
        {
            int offset = arena.Header.VertexDataOffset + frame.VertexByteOffset +
                         vertexIndex * LottieBakedIr.PackedVertexStride;
            short x = LottieBakedIr.ReadInt16(arena.Bytes, offset);
            short y = LottieBakedIr.ReadInt16(arena.Bytes, offset + 2);
            return new Vector2(
                arena.Header.PositionCenter.x + arena.Header.PositionExtent.x *
                x / short.MaxValue,
                arena.Header.PositionCenter.y + arena.Header.PositionExtent.y *
                y / short.MaxValue);
        }

        private const string IdentityShapeTransform =
            "{\"ty\":\"tr\",\"a\":{\"a\":0,\"k\":[0,0]}," +
            "\"p\":{\"a\":0,\"k\":[0,0]},\"s\":{\"a\":0,\"k\":[100,100]}," +
            "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}";
    }
}
