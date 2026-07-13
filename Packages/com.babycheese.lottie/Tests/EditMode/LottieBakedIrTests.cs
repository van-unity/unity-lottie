using System;
using System.Globalization;
using System.Text;
using BabyCheese.Lottie.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieBakedIrTests
    {
        [Test]
        public void WriterIsDeterministicAcrossCulturesAndRoundTripsPackedGeometry()
        {
            var frames = CreateFrames();
            var originalCulture = CultureInfo.CurrentCulture;
            byte[] english;
            byte[] french;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                english = LottieBakedIrWriter.Write(frames);
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                french = LottieBakedIrWriter.Write(frames);
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }

            CollectionAssert.AreEqual(english, french);
            Assert.That(
                LottieBakedIr.TryReadHeader(english, out var header, out var error),
                Is.True,
                error);
            Assert.That(header.FrameCount, Is.EqualTo(2));
            Assert.That(header.Version, Is.EqualTo(3));
            Assert.That(header.MaxVertexCount, Is.EqualTo(4));
            Assert.That(header.MaxIndexCount, Is.EqualTo(6));

            using (var arena = new LottieGeometryArena(english))
            {
                var frame = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 1);
                Assert.That(frame.VertexCount, Is.EqualTo(4));
                Assert.That(frame.IndexCount, Is.EqualTo(6));

                var sourceVertex = frames[1].Vertices[2];
                var decodedVertex = DecodePosition(arena, frame, 2);
                var tolerance = math.max(header.PositionExtent.x, header.PositionExtent.y) /
                                short.MaxValue + 0.000001f;
                Assert.That(decodedVertex.x, Is.EqualTo(sourceVertex.x).Within(tolerance));
                Assert.That(decodedVertex.y, Is.EqualTo(sourceVertex.y).Within(tolerance));

                var colorOffset = header.VertexDataOffset + frame.VertexByteOffset +
                                  2 * LottieBakedIr.PackedVertexStride + 4;
                Assert.That(arena.Bytes[colorOffset], Is.EqualTo(frames[1].Colors[2].r));
                Assert.That(arena.Bytes[colorOffset + 1], Is.EqualTo(frames[1].Colors[2].g));
                Assert.That(arena.Bytes[colorOffset + 2], Is.EqualTo(frames[1].Colors[2].b));
                Assert.That(arena.Bytes[colorOffset + 3], Is.EqualTo(frames[1].Colors[2].a));
                Assert.That(
                    LottieBakedIr.ReadInt32(arena.Bytes, colorOffset + 4),
                    Is.EqualTo(frames[1].LayerOwners[2]));

                var lastIndexOffset = header.IndexDataOffset + frame.IndexByteOffset +
                                      (frame.IndexCount - 1) * sizeof(uint);
                Assert.That(
                    LottieBakedIr.ReadUInt32(arena.Bytes, lastIndexOffset),
                    Is.EqualTo((uint)frames[1].Indices[frame.IndexCount - 1]));
            }
        }

        [Test]
        public void ReaderRejectsStaleTruncatedAndOutOfRangePayloads()
        {
            var valid = LottieBakedIrWriter.Write(CreateFrames());

            var stale = (byte[])valid.Clone();
            WriteUInt32(stale, 4, 2);
            Assert.That(LottieBakedIr.TryReadHeader(stale, out _, out var staleError), Is.False);
            StringAssert.Contains("version", staleError);
            StringAssert.Contains("expected 3", staleError);

            var truncated = new byte[valid.Length - 1];
            Buffer.BlockCopy(valid, 0, truncated, 0, truncated.Length);
            Assert.That(LottieBakedIr.TryReadHeader(truncated, out _, out var lengthError), Is.False);
            StringAssert.Contains("length", lengthError);

            var invalidIndex = (byte[])valid.Clone();
            Assert.That(LottieBakedIr.TryReadHeader(valid, out var header, out _), Is.True);
            WriteUInt32(invalidIndex, header.IndexDataOffset, uint.MaxValue);
            Assert.That(LottieBakedIr.TryReadHeader(invalidIndex, out _, out var indexError), Is.False);
            StringAssert.Contains("references vertex", indexError);

            var invalidOwner = (byte[])valid.Clone();
            WriteUInt32(invalidOwner, header.VertexDataOffset + 8, unchecked((uint)-2));
            Assert.That(LottieBakedIr.TryReadHeader(invalidOwner, out _, out var ownerError), Is.False);
            StringAssert.Contains("layer owner", ownerError);
        }

        [Test]
        public void WriterSharesIdenticalVertexAndTopologyBlocksAcrossFrames()
        {
            LottieBakedMeshFrame first = CreateTriangleFrame(Vector3.zero);
            LottieBakedMeshFrame morph = CreateTriangleFrame(new Vector3(0.25f, 0f, 0f));
            byte[] bytes = LottieBakedIrWriter.Write(new[] { first, first, morph });

            Assert.That(
                LottieBakedIr.TryReadHeader(bytes, out LottieBakedIrHeader header, out string error),
                Is.True,
                error);
            using var arena = new LottieGeometryArena(bytes);
            LottieBakedIrFrame frame0 = LottieBakedIr.ReadFrame(arena.Bytes, header, 0);
            LottieBakedIrFrame frame1 = LottieBakedIr.ReadFrame(arena.Bytes, header, 1);
            LottieBakedIrFrame frame2 = LottieBakedIr.ReadFrame(arena.Bytes, header, 2);

            Assert.That(frame1.VertexByteOffset, Is.EqualTo(frame0.VertexByteOffset));
            Assert.That(frame2.VertexByteOffset, Is.Not.EqualTo(frame0.VertexByteOffset));
            Assert.That(frame1.IndexByteOffset, Is.EqualTo(frame0.IndexByteOffset));
            Assert.That(frame2.IndexByteOffset, Is.EqualTo(frame0.IndexByteOffset));
            Assert.That(
                header.IndexDataOffset - header.VertexDataOffset,
                Is.EqualTo(2 * frame0.VertexCount * LottieBakedIr.PackedVertexStride));
            Assert.That(
                header.GradientTableOffset - header.IndexDataOffset,
                Is.EqualTo(frame0.IndexCount * sizeof(uint)));
        }

        [Test]
        public void ReaderRejectsPartialOverlapInSharedFrameRange()
        {
            LottieBakedMeshFrame frame = CreateTriangleFrame(Vector3.zero);
            byte[] bytes = LottieBakedIrWriter.Write(new[] { frame, frame });
            Assert.That(
                LottieBakedIr.TryReadHeader(bytes, out LottieBakedIrHeader header, out string error),
                Is.True,
                error);

            int secondRecord = header.FrameTableOffset + header.FrameRecordStride;
            WriteUInt32(bytes, secondRecord, (uint)LottieBakedIr.PackedVertexStride);
            WriteUInt32(bytes, secondRecord + 4, 2);

            Assert.That(LottieBakedIr.TryReadHeader(bytes, out _, out error), Is.False);
            StringAssert.Contains("non-canonical overlapping vertex range", error);
        }

        [Test]
        public void GradientStopsAndCoordinatesRoundTripAndShareOneLinearPointAtlas()
        {
            var gradient = new LottieBakedGradient(
                new Vector2(0.25f, -0.5f),
                new[]
                {
                    new LottieBakedGradientColorStop(0f, new Color32(32, 64, 96, 255)),
                    new LottieBakedGradientColorStop(0.5f, new Color32(128, 96, 64, 255)),
                    new LottieBakedGradientColorStop(0.5f, new Color32(224, 192, 160, 255))
                },
                new[]
                {
                    new LottieBakedGradientOpacityStop(0f, 32),
                    new LottieBakedGradientOpacityStop(1f, 224)
                });
            var frame = new LottieBakedMeshFrame(
                new[] { Vector3.zero, Vector3.right, Vector3.up },
                new Color32[] { Color.white, Color.white, Color.white },
                new[] { 0, 0, 0 },
                new[]
                {
                    new LottieBakedGradientVertex(new Vector2(0f, 0f), -1),
                    new LottieBakedGradientVertex(new Vector2(1f, 0f), -1),
                    new LottieBakedGradientVertex(new Vector2(0f, 1f), -1)
                },
                new[] { gradient },
                new[] { 0, 1, 2 },
                new Bounds(
                    new Vector3(0.5f, 0.5f, 0f),
                    new Vector3(1f, 1f, 0f)));

            byte[] bytes = LottieBakedIrWriter.Write(new[] { frame, frame });
            Assert.That(
                LottieBakedIr.TryReadHeader(bytes, out LottieBakedIrHeader header, out string error),
                Is.True,
                error);
            Assert.That(header.GradientCount, Is.EqualTo(1), "Identical frame gradients were not deduplicated.");
            Assert.That(header.MaximumGradientStopCount, Is.EqualTo(3));

            using var arena = new LottieGeometryArena(bytes);
            LottieBakedIrGradient decoded = LottieBakedIr.ReadGradient(arena.Bytes, arena.Header, 0);
            Assert.That(decoded.ColorStopCount, Is.EqualTo(3));
            Assert.That(decoded.OpacityStopCount, Is.EqualTo(2));
            Assert.That(decoded.FocalPoint.x, Is.EqualTo(0.25f));
            Assert.That(decoded.FocalPoint.y, Is.EqualTo(-0.5f));
            LottieBakedIrFrame decodedFrame = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 0);
            int vertexOffset = header.VertexDataOffset + decodedFrame.VertexByteOffset;
            Assert.That(LottieBakedIr.ReadSingle(arena.Bytes, vertexOffset + 12), Is.Zero);
            Assert.That(LottieBakedIr.ReadInt32(arena.Bytes, vertexOffset + 20), Is.EqualTo(-1));

            Texture2D first = arena.GetOrCreateGradientAtlas("Gradient test atlas");
            Texture2D second = arena.GetOrCreateGradientAtlas("Ignored second name");
            Assert.That(second, Is.SameAs(first));
            Assert.That(first.format, Is.EqualTo(TextureFormat.RGBA32));
            Assert.That(first.filterMode, Is.EqualTo(FilterMode.Point));
            Assert.That(first.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));
            Assert.That(first.mipmapCount, Is.EqualTo(1));
            Assert.That(first.isReadable, Is.False);
        }

        [Test]
        public void MoreThanSixtyFourStopsUsesBoundedCpuVertexFallback()
        {
            LottieBakedMeshFrame[] frames = LottieMeshBaker.Bake(
                JObject.Parse(GradientStressComposition(1, 65)),
                out string diagnostic);

            StringAssert.Contains("more than 64 color or opacity stops", diagnostic);
            Assert.That(frames, Has.Length.EqualTo(1));
            Assert.That(frames[0].Gradients, Is.Empty);
            Assert.That(
                Array.TrueForAll(frames[0].GradientVertices, vertex => vertex.Selector == 0),
                Is.True);
            byte[] bytes = LottieBakedIrWriter.Write(frames);
            Assert.That(
                LottieBakedIr.TryReadHeader(bytes, out LottieBakedIrHeader header, out string error),
                Is.True,
                error);
            Assert.That(header.GradientCount, Is.Zero);
        }

        [Test]
        public void MoreThanWebGlSafeRowsKeepsFirstRowsAndFallsBackWithoutWriterFailure()
        {
            int gradientCount = LottieBakedIr.MaximumGradientCount + 1;
            LottieBakedMeshFrame[] frames = LottieMeshBaker.Bake(
                JObject.Parse(GradientStressComposition(gradientCount, 2)),
                out string diagnostic);

            StringAssert.Contains(
                $"limit of {LottieBakedIr.MaximumGradientCount} unique stop rows",
                diagnostic);
            Assert.That(frames, Has.Length.EqualTo(1));
            Assert.That(frames[0].Gradients, Has.Length.EqualTo(LottieBakedIr.MaximumGradientCount));
            Assert.That(
                Array.Exists(frames[0].GradientVertices, vertex => vertex.Selector == 0),
                Is.True,
                "The first gradient beyond the shared atlas capacity did not use the CPU fallback.");
            Assert.That(
                Array.Exists(frames[0].GradientVertices, vertex => vertex.Selector != 0),
                Is.True);

            byte[] bytes = LottieBakedIrWriter.Write(frames);
            Assert.That(
                LottieBakedIr.TryReadHeader(bytes, out LottieBakedIrHeader header, out string error),
                Is.True,
                error);
            Assert.That(header.GradientCount, Is.EqualTo(LottieBakedIr.MaximumGradientCount));
        }

        [Test]
        public void WriterRejectsNonFiniteVerticesAndInvalidIndices()
        {
            var invalidVertex = new LottieBakedMeshFrame(
                new[] { new Vector3(float.NaN, 0f, 0f) },
                new[] { new Color32(1, 2, 3, 4) },
                Array.Empty<int>(),
                new Bounds());
            Assert.That(
                () => LottieBakedIrWriter.Write(new[] { invalidVertex }),
                Throws.ArgumentException.With.Message.Contains("not finite 2D data"));

            var invalidIndex = new LottieBakedMeshFrame(
                new[] { Vector3.zero },
                new[] { new Color32(1, 2, 3, 4) },
                new[] { 1 },
                new Bounds());
            Assert.That(
                () => LottieBakedIrWriter.Write(new[] { invalidIndex }),
                Throws.ArgumentException.With.Message.Contains("references vertex"));

            var invalidOwners = new LottieBakedMeshFrame(
                new[] { Vector3.zero },
                new[] { new Color32(1, 2, 3, 4) },
                Array.Empty<int>(),
                Array.Empty<int>(),
                new Bounds());
            Assert.That(
                () => LottieBakedIrWriter.Write(new[] { invalidOwners }),
                Throws.ArgumentException.With.Message.Contains("layer owners"));
        }

        [Test]
        public void PersistedRecordViewsRemainUnmanaged()
        {
            Assert.That(UnsafeUtility.IsUnmanaged<LottieBakedIrHeader>(), Is.True);
            Assert.That(UnsafeUtility.IsUnmanaged<LottieBakedIrFrame>(), Is.True);
            Assert.That(UnsafeUtility.IsUnmanaged<LottieBakedIrGradient>(), Is.True);
        }

        private static LottieBakedMeshFrame[] CreateFrames()
        {
            return new[]
            {
                new LottieBakedMeshFrame(
                    new[]
                    {
                        new Vector3(-2f, -1f, 0f),
                        new Vector3(2f, -1f, 0f),
                        new Vector3(0f, 3f, 0f)
                    },
                    new[]
                    {
                        new Color32(255, 0, 0, 255),
                        new Color32(0, 255, 0, 128),
                        new Color32(0, 0, 255, 64)
                    },
                    new[] { 0, 0, 0 },
                    new[] { 0, 1, 2 },
                    new Bounds(new Vector3(0f, 1f, 0f), new Vector3(4f, 4f, 0f))),
                new LottieBakedMeshFrame(
                    new[]
                    {
                        new Vector3(-3.25f, -2.5f, 0f),
                        new Vector3(4.5f, -2.5f, 0f),
                        new Vector3(4.5f, 5.75f, 0f),
                        new Vector3(-3.25f, 5.75f, 0f)
                    },
                    new[]
                    {
                        new Color32(1, 2, 3, 4),
                        new Color32(5, 6, 7, 8),
                        new Color32(9, 10, 11, 12),
                        new Color32(13, 14, 15, 16)
                    },
                    new[] { 1, 1, 1, 1 },
                    new[] { 0, 1, 2, 0, 2, 3 },
                    new Bounds(new Vector3(0.625f, 1.625f, 0f), new Vector3(7.75f, 8.25f, 0f)))
            };
        }

        private static LottieBakedMeshFrame CreateTriangleFrame(Vector3 firstVertexOffset)
        {
            return new LottieBakedMeshFrame(
                new[]
                {
                    new Vector3(-1f, -1f, 0f) + firstVertexOffset,
                    new Vector3(1f, -1f, 0f),
                    new Vector3(0f, 1f, 0f)
                },
                new[]
                {
                    new Color32(255, 0, 0, 255),
                    new Color32(0, 255, 0, 255),
                    new Color32(0, 0, 255, 255)
                },
                new[] { 0, 0, 0 },
                new[] { 0, 1, 2 },
                new Bounds(Vector3.zero, new Vector3(2.5f, 2f, 0f)));
        }

        private static string GradientStressComposition(int gradientCount, int stopCount)
        {
            var json = new StringBuilder(gradientCount * 420);
            json.Append(
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":1,\"w\":32,\"h\":32," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":1,\"st\":0," +
                "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]},\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
                "\"o\":{\"a\":0,\"k\":100}},\"shapes\":[");
            for (var gradientIndex = 0; gradientIndex < gradientCount; gradientIndex++)
            {
                if (gradientIndex > 0)
                    json.Append(',');
                json.Append(
                    "{\"ty\":\"gr\",\"it\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                    "\"s\":{\"a\":0,\"k\":[12,12]},\"r\":{\"a\":0,\"k\":0}}," +
                    "{\"ty\":\"gf\",\"o\":{\"a\":0,\"k\":100},\"r\":1,\"t\":1," +
                    "\"s\":{\"a\":0,\"k\":[10,16]},\"e\":{\"a\":0,\"k\":[22,16]}," +
                    "\"g\":{\"p\":");
                json.Append(stopCount.ToString(CultureInfo.InvariantCulture));
                json.Append(",\"k\":{\"a\":0,\"k\":[");
                for (var stopIndex = 0; stopIndex < stopCount; stopIndex++)
                {
                    if (stopIndex > 0)
                        json.Append(',');
                    float offset = stopCount == 2
                        ? (stopIndex == 0 ? 0f : 0.75f + gradientIndex * 0.00001f)
                        : stopIndex / (float)(stopCount - 1);
                    json.Append(offset.ToString("R", CultureInfo.InvariantCulture));
                    json.Append(stopIndex == 0 ? ",1,0,0" : ",0,0,1");
                }
                json.Append(
                    "]}}},{\"ty\":\"tr\",\"a\":{\"a\":0,\"k\":[0,0]}," +
                    "\"p\":{\"a\":0,\"k\":[0,0]},\"s\":{\"a\":0,\"k\":[100,100]}," +
                    "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}]}" );
            }
            json.Append("]}]}");
            return json.ToString();
        }

        private static float2 DecodePosition(
            LottieGeometryArena arena,
            LottieBakedIrFrame frame,
            int vertexIndex)
        {
            var offset = arena.Header.VertexDataOffset + frame.VertexByteOffset +
                         vertexIndex * LottieBakedIr.PackedVertexStride;
            var x = LottieBakedIr.ReadInt16(arena.Bytes, offset);
            var y = LottieBakedIr.ReadInt16(arena.Bytes, offset + 2);
            return arena.Header.PositionCenter + arena.Header.PositionExtent *
                new float2(x / (float)short.MaxValue, y / (float)short.MaxValue);
        }

        private static void WriteUInt32(byte[] bytes, int offset, uint value)
        {
            bytes[offset] = (byte)value;
            bytes[offset + 1] = (byte)(value >> 8);
            bytes[offset + 2] = (byte)(value >> 16);
            bytes[offset + 3] = (byte)(value >> 24);
        }
    }
}
