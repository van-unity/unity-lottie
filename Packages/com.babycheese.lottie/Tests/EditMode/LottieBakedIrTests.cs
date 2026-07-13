using System;
using System.Globalization;
using BabyCheese.Lottie.Editor;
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
            stale[4] = 0xff;
            Assert.That(LottieBakedIr.TryReadHeader(stale, out _, out var staleError), Is.False);
            StringAssert.Contains("version", staleError);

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
