using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BabyCheese.Lottie.Editor;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottiePropertyIrTests
    {
        [Test]
        public void WriterIsCultureDeterministicAndPreservesOwnersAndEscapedPropertyPointers()
        {
            const string json = @"
            {
              ""layers"": [
                {
                  ""ind"": 7,
                  ""parent"": 3,
                  ""ty"": 4,
                  ""nm"": ""Root layer"",
                  ""ks"": {
                    ""a"": { ""a"": 0, ""k"": [1, 2, 0] },
                    ""p"": { ""a"": 0, ""k"": [10, 20] },
                    ""s"": { ""a"": 0, ""k"": [100, 200, 100] },
                    ""r"": { ""a"": 0, ""k"": 45 },
                    ""o"": { ""a"": 0, ""k"": 75 }
                  },
                  ""shapes"": [
                    {
                      ""ty"": ""gr"",
                      ""it"": [
                        {
                          ""ty"": ""fl"",
                          ""c"": { ""a"": 0, ""k"": [0.1, 0.2, 0.3] },
                          ""o"": { ""a"": 0, ""k"": 80 },
                          ""custom/~value"": { ""a"": 0, ""k"": [1, 2, 3, 4] }
                        },
                        {
                          ""ty"": ""sh"",
                          ""ks"": {
                            ""a"": 0,
                            ""k"": { ""i"": [], ""o"": [], ""v"": [], ""c"": true }
                          }
                        },
                        {
                          ""ty"": ""gf"",
                          ""g"": { ""p"": 1, ""k"": { ""a"": 0, ""k"": [0, 0.1, 0.2, 0.3] } },
                          ""o"": { ""a"": 0, ""k"": 100 },
                          ""s"": { ""a"": 0, ""k"": [0, 0] },
                          ""e"": { ""a"": 0, ""k"": [100, 0] }
                        },
                        {
                          ""ty"": ""tr"",
                          ""p"": { ""a"": 0, ""k"": [3, 4] },
                          ""o"": { ""a"": 0, ""k"": 50 }
                        }
                      ]
                    }
                  ],
                  ""t"": { ""d"": { ""k"": [{ ""s"": { ""t"": ""ignored"" } }] } }
                }
              ],
              ""assets"": [
                {
                  ""id"": ""pre/~id"",
                  ""layers"": [
                    {
                      ""ind"": 9,
                      ""ty"": 3,
                      ""nm"": ""Precomp layer"",
                      ""ks"": { ""p"": { ""a"": 0, ""k"": [5, 6] } },
                      ""tm"": { ""a"": 0, ""k"": 2 }
                    }
                  ]
                },
                { ""id"": ""image-only"" },
                { ""id"": ""empty-precomp"", ""layers"": [] }
              ]
            }";

            var originalCulture = CultureInfo.CurrentCulture;
            byte[] english;
            byte[] french;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                english = LottiePropertyIrWriter.WriteJson(json);
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                french = LottiePropertyIrWriter.WriteJson(json);
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }

            CollectionAssert.AreEqual(english, french);
            Assert.That(
                LottiePropertyIr.TryReadHeader(english, out var header, out var error),
                Is.True,
                error);
            Assert.That(header.Version, Is.EqualTo(3));
            Assert.That(header.HeaderSize, Is.EqualTo(128));
            Assert.That(header.CompositionCount, Is.EqualTo(3));
            Assert.That(header.LayerCount, Is.EqualTo(2));
            Assert.That(header.PropertyCount, Is.EqualTo(15));
            Assert.That(header.KeyframeCount, Is.Zero);
            Assert.That(
                LottiePropertyIrWriter.EscapePointerSegment("custom/~value"),
                Is.EqualTo("custom~1~0value"));
            const string unicodePath = "$/layers/0/shapes/é/😀";
            Assert.That(
                LottiePropertyIr.ComputePropertyId(unicodePath.AsSpan()),
                Is.EqualTo(LottiePropertyIr.ComputePropertyId(
                    Encoding.UTF8.GetBytes(unicodePath))));
            Assert.That(
                LottieAsset.ComputePropertyId(unicodePath.AsSpan()),
                Is.EqualTo(LottiePropertyIr.ComputePropertyId(unicodePath.AsSpan())));

            using var storage = new NativeArray<byte>(english, Allocator.Temp);
            LottiePropertyIrCompositionRecord root = LottiePropertyIr.ReadComposition(storage, header, 0);
            LottiePropertyIrCompositionRecord precomp = LottiePropertyIr.ReadComposition(storage, header, 1);
            LottiePropertyIrCompositionRecord emptyPrecomp = LottiePropertyIr.ReadComposition(storage, header, 2);
            Assert.That(root.SourceAssetIndex, Is.EqualTo(-1));
            Assert.That(ReadString(english, root.JsonPointerOffset, root.JsonPointerLength), Is.EqualTo("$"));
            Assert.That(root.FirstLayer, Is.Zero);
            Assert.That(root.LayerCount, Is.EqualTo(1));
            Assert.That(precomp.SourceAssetIndex, Is.Zero);
            Assert.That(ReadString(english, precomp.JsonPointerOffset, precomp.JsonPointerLength),
                Is.EqualTo("$/assets/0"));
            Assert.That(ReadString(english, precomp.IdOffset, precomp.IdLength), Is.EqualTo("pre/~id"));
            Assert.That(emptyPrecomp.SourceAssetIndex, Is.EqualTo(2));
            Assert.That(emptyPrecomp.LayerCount, Is.Zero);

            LottiePropertyIrLayerRecord rootLayer = LottiePropertyIr.ReadLayer(storage, header, 0);
            LottiePropertyIrLayerRecord precompLayer = LottiePropertyIr.ReadLayer(storage, header, 1);
            Assert.That(rootLayer.CompositionIndex, Is.Zero);
            Assert.That(rootLayer.SourceArrayIndex, Is.Zero);
            Assert.That(rootLayer.LayerId, Is.EqualTo(7));
            Assert.That(rootLayer.ParentLayerId, Is.EqualTo(3));
            Assert.That(rootLayer.LayerType, Is.EqualTo(4));
            Assert.That(ReadString(english, rootLayer.JsonPointerOffset, rootLayer.JsonPointerLength),
                Is.EqualTo("$/layers/0"));
            Assert.That(ReadString(english, rootLayer.NameOffset, rootLayer.NameLength),
                Is.EqualTo("Root layer"));
            Assert.That(precompLayer.CompositionIndex, Is.EqualTo(1));
            Assert.That(ReadString(english, precompLayer.JsonPointerOffset, precompLayer.JsonPointerLength),
                Is.EqualTo("$/assets/0/layers/0"));

            Dictionary<string, LottiePropertyIrPropertyRecord> properties = ReadProperties(
                english,
                storage,
                header);
            const string canonicalBindingPath = "$/layers/0/ks/p";
            Assert.That(properties, Does.ContainKey(canonicalBindingPath));
            Assert.That(
                properties[canonicalBindingPath].PropertyId,
                Is.EqualTo(LottiePropertyIr.ComputePropertyId(
                    Encoding.UTF8.GetBytes(canonicalBindingPath))));
            const string escapedPath = "$/layers/0/shapes/0/it/0/custom~1~0value";
            Assert.That(properties, Does.ContainKey(escapedPath));
            Assert.That(properties[escapedPath].Kind, Is.EqualTo(LottiePropertyKind.Shape));
            Assert.That(properties[escapedPath].ValueType, Is.EqualTo(LottiePropertyValueType.Float4));
            Assert.That(properties[escapedPath].ValueOrigin, Is.EqualTo(new float4(1f, 2f, 3f, 4f)));
            Assert.That(
                properties[escapedPath].PropertyId,
                Is.EqualTo(LottiePropertyIr.ComputePropertyId(Encoding.UTF8.GetBytes(escapedPath))));

            const string colorPath = "$/layers/0/shapes/0/it/0/c";
            Assert.That(properties[colorPath].Kind, Is.EqualTo(LottiePropertyKind.Color));
            Assert.That(properties[colorPath].ValueType, Is.EqualTo(LottiePropertyValueType.Float4));
            Assert.That(properties[colorPath].ValueOrigin.w, Is.EqualTo(1f));
            Assert.That(properties["$/layers/0/ks/o"].Kind, Is.EqualTo(LottiePropertyKind.Opacity));
            Assert.That(properties["$/layers/0/ks/a"].ValueType, Is.EqualTo(LottiePropertyValueType.Float2));
            Assert.That(properties["$/layers/0/ks/s"].ValueOrigin, Is.EqualTo(new float4(100f, 200f, 0f, 0f)));
            Assert.That(properties, Does.Not.ContainKey("$/layers/0/shapes/0/it/1/ks"));
            Assert.That(properties, Does.Not.ContainKey("$/layers/0/shapes/0/it/2/g/k"));
            Assert.That(properties, Does.Not.ContainKey("$/layers/0/t/d/k"));
        }

        [Test]
        public void WriterPersistsTimingRoutingParentMatteAndNestedPrecompositionLinks()
        {
            const string json = @"
            {
              ""layers"": [
                {
                  ""ind"": 10,
                  ""ty"": 4,
                  ""ip"": -2.5,
                  ""op"": 20,
                  ""st"": 1.25,
                  ""sr"": -2,
                  ""bm"": 3,
                  ""td"": 1,
                  ""shapes"": []
                },
                {
                  ""ind"": 11,
                  ""parent"": 10,
                  ""ty"": 0,
                  ""refId"": ""nested"",
                  ""ip"": 0,
                  ""op"": 12.5,
                  ""st"": -3,
                  ""sr"": 0.5,
                  ""tt"": 2
                }
              ],
              ""assets"": [
                {
                  ""id"": ""nested"",
                  ""layers"": [{ ""ind"": 20, ""ty"": 0, ""refId"": ""deep"" }]
                },
                {
                  ""id"": ""deep"",
                  ""layers"": [{ ""ind"": 30, ""ty"": 4, ""shapes"": [] }]
                }
              ]
            }";

            byte[] bytes = LottiePropertyIrWriter.WriteJson(json);
            Assert.That(
                LottiePropertyIr.TryReadHeader(bytes, out var header, out var error),
                Is.True,
                error);
            Assert.That(header.LayerRecordStride, Is.EqualTo(104));
            Assert.That(header.CompositionCount, Is.EqualTo(3));
            Assert.That(header.LayerCount, Is.EqualTo(4));

            using var storage = new NativeArray<byte>(bytes, Allocator.Temp);
            LottiePropertyIrCompositionRecord rootComposition =
                LottiePropertyIr.ReadComposition(storage, header, 0);
            LottiePropertyIrCompositionRecord nestedComposition =
                LottiePropertyIr.ReadComposition(storage, header, 1);
            LottiePropertyIrCompositionRecord deepComposition =
                LottiePropertyIr.ReadComposition(storage, header, 2);
            Assert.That(nestedComposition.FirstLayer, Is.EqualTo(2));
            Assert.That(deepComposition.FirstLayer, Is.EqualTo(3));
            Assert.That(rootComposition.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(nestedComposition.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(deepComposition.RenderPath, Is.EqualTo(RenderPath.Mesh));

            LottiePropertyIrLayerRecord matteProvider =
                LottiePropertyIr.ReadLayer(storage, header, 0);
            Assert.That(matteProvider.InFrame, Is.EqualTo(-2.5f));
            Assert.That(matteProvider.OutFrame, Is.EqualTo(20f));
            Assert.That(matteProvider.StartFrame, Is.EqualTo(1.25f));
            Assert.That(matteProvider.Stretch, Is.EqualTo(-2f));
            Assert.That(matteProvider.BlendMode, Is.EqualTo(3));
            Assert.That(matteProvider.TrackMatteType, Is.Zero);
            Assert.That(matteProvider.TrackMatteProviderType, Is.EqualTo(1));
            Assert.That(matteProvider.ParentLayerIndex, Is.EqualTo(-1));
            Assert.That(matteProvider.MatteProviderLayerIndex, Is.EqualTo(-1));
            Assert.That(matteProvider.MatteConsumerLayerIndex, Is.EqualTo(1));
            Assert.That(matteProvider.ReferencedCompositionIndex, Is.EqualTo(-1));
            Assert.That(matteProvider.RenderPath, Is.EqualTo(RenderPath.Native));

            LottiePropertyIrLayerRecord matteConsumer =
                LottiePropertyIr.ReadLayer(storage, header, 1);
            Assert.That(matteConsumer.ParentLayerId, Is.EqualTo(10));
            Assert.That(matteConsumer.ParentLayerIndex, Is.Zero);
            Assert.That(matteConsumer.TrackMatteType, Is.EqualTo(2));
            Assert.That(matteConsumer.MatteProviderLayerIndex, Is.Zero);
            Assert.That(matteConsumer.MatteConsumerLayerIndex, Is.EqualTo(-1));
            Assert.That(matteConsumer.ReferencedCompositionIndex, Is.EqualTo(1));
            Assert.That(
                ReadString(
                    bytes,
                    matteConsumer.ReferencedAssetIdOffset,
                    matteConsumer.ReferencedAssetIdLength),
                Is.EqualTo("nested"));
            Assert.That(matteConsumer.RenderPath, Is.EqualTo(RenderPath.Native));

            LottiePropertyIrLayerRecord nestedReference =
                LottiePropertyIr.ReadLayer(storage, header, 2);
            Assert.That(nestedReference.ReferencedCompositionIndex, Is.EqualTo(2));
            Assert.That(nestedReference.RenderPath, Is.EqualTo(RenderPath.Native));
            LottiePropertyIrLayerRecord deepShape =
                LottiePropertyIr.ReadLayer(storage, header, 3);
            Assert.That(deepShape.RenderPath, Is.EqualTo(RenderPath.Mesh));

            var invalidParent = (byte[])bytes.Clone();
            WriteInt32(
                invalidParent,
                header.LayerTableOffset + header.LayerRecordStride + 76,
                3);
            Assert.That(
                LottiePropertyIr.TryReadHeader(invalidParent, out _, out var parentError),
                Is.False);
            StringAssert.Contains("parent linkage", parentError);

            var invalidMatte = (byte[])bytes.Clone();
            WriteInt32(invalidMatte, header.LayerTableOffset + 84, -1);
            Assert.That(
                LottiePropertyIr.TryReadHeader(invalidMatte, out _, out var matteError),
                Is.False);
            StringAssert.Contains("track-matte linkage", matteError);

            var invalidPrecomp = (byte[])bytes.Clone();
            WriteInt32(
                invalidPrecomp,
                header.LayerTableOffset + header.LayerRecordStride + 88,
                2);
            Assert.That(
                LottiePropertyIr.TryReadHeader(invalidPrecomp, out _, out var precompError),
                Is.False);
            StringAssert.Contains("precomposition linkage", precompError);

            var invalidCompositionRoute = (byte[])bytes.Clone();
            WriteInt32(
                invalidCompositionRoute,
                header.CompositionTableOffset + 28,
                7);
            Assert.That(
                LottiePropertyIr.TryReadHeader(
                    invalidCompositionRoute,
                    out _,
                    out var compositionRouteError),
                Is.False);
            StringAssert.Contains("render path", compositionRouteError);
        }

        [Test]
        public void WriterPreservesImageAssetReferenceWithoutCreatingCompositionLink()
        {
            byte[] bytes = LottiePropertyIrWriter.WriteJson(@"
            {
              ""layers"": [{ ""ind"": 1, ""ty"": 2, ""refId"": ""image"" }],
              ""assets"": [{ ""id"": ""image"", ""u"": ""images/"", ""p"": ""pixel.png"" }]
            }");
            Assert.That(
                LottiePropertyIr.TryReadHeader(bytes, out var header, out var error),
                Is.True,
                error);
            using var storage = new NativeArray<byte>(bytes, Allocator.Temp);
            LottiePropertyIrLayerRecord imageLayer =
                LottiePropertyIr.ReadLayer(storage, header, 0);
            LottiePropertyIrCompositionRecord root =
                LottiePropertyIr.ReadComposition(storage, header, 0);
            Assert.That(root.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(imageLayer.ReferencedCompositionIndex, Is.EqualTo(-1));
            Assert.That(
                ReadString(
                    bytes,
                    imageLayer.ReferencedAssetIdOffset,
                    imageLayer.ReferencedAssetIdLength),
                Is.EqualTo("image"));
            Assert.That(imageLayer.RenderPath, Is.EqualTo(RenderPath.Native));
        }

        [Test]
        public void AnimatedPositionRoundTripsDeltaQuantizationAndEvaluationFields()
        {
            const string json = @"
            {
              ""layers"": [
                {
                  ""ks"": {
                    ""p"": {
                      ""a"": 1,
                      ""k"": [
                        {
                          ""t"": -1.5,
                          ""s"": [0, 0],
                          ""e"": [999, 999],
                          ""o"": { ""x"": [0.2, 0.3], ""y"": [0.1, 0.4] },
                          ""i"": { ""x"": [0.7, 0.8], ""y"": [0.6, 0.9] },
                          ""to"": [1, 2, 0],
                          ""ti"": [-1, -2, 0]
                        },
                        {
                          ""t"": 2.25,
                          ""s"": [10, 20],
                          ""e"": [20, 5],
                          ""h"": 1,
                          ""o"": { ""x"": 0.4, ""y"": 0.5 },
                          ""i"": { ""x"": 0.6, ""y"": 0.7 }
                        },
                        { ""t"": 10, ""s"": [20, 5] }
                      ]
                    },
                    ""o"": {
                      ""a"": 1,
                      ""k"": [
                        { ""t"": 0, ""s"": [100], ""e"": [50] },
                        { ""t"": 10 }
                      ]
                    }
                  },
                  ""shapes"": [
                    {
                      ""ty"": ""fl"",
                      ""c"": {
                        ""a"": 1,
                        ""k"": [
                          { ""t"": 0, ""s"": [1, 0, 0, 1], ""e"": [0, 1, 0, 0.5] },
                          { ""t"": 10, ""s"": [0, 1, 0, 0.5] }
                        ]
                      }
                    }
                  ]
                }
              ]
            }";

            byte[] bytes = LottiePropertyIrWriter.WriteJson(json);
            Assert.That(
                LottiePropertyIr.TryReadHeader(bytes, out var header, out var error),
                Is.True,
                error);
            Assert.That(header.PropertyCount, Is.EqualTo(3));
            Assert.That(header.KeyframeCount, Is.EqualTo(7));
            Assert.That(header.TimeDeltaStride, Is.EqualTo(2));
            Assert.That(header.KeyframeFlagsStride, Is.EqualTo(1));
            Assert.That(header.ValueDeltaStride, Is.EqualTo(8));
            Assert.That(header.HandleStride, Is.EqualTo(16));
            Assert.That(header.SpatialTangentStride, Is.EqualTo(16));
            Assert.That(header.OutHandleXDataOffset % 16, Is.Zero);
            Assert.That(header.TimeDeltaDataOffset, Is.LessThan(header.KeyframeFlagsDataOffset));
            Assert.That(header.KeyframeFlagsDataOffset, Is.LessThan(header.ValueDeltaDataOffset));
            Assert.That(header.ValueDeltaDataOffset, Is.LessThan(header.OutHandleXDataOffset));
            Assert.That(header.OutHandleXDataOffset, Is.LessThan(header.OutHandleYDataOffset));
            Assert.That(header.OutHandleYDataOffset, Is.LessThan(header.InHandleXDataOffset));
            Assert.That(header.InHandleXDataOffset, Is.LessThan(header.InHandleYDataOffset));
            Assert.That(header.InHandleYDataOffset, Is.LessThan(header.SpatialOutDataOffset));
            Assert.That(header.SpatialOutDataOffset, Is.LessThan(header.SpatialInDataOffset));
            Assert.That(header.SpatialInDataOffset, Is.LessThan(header.StringDataOffset));

            using var storage = new NativeArray<byte>(bytes, Allocator.Temp);
            LottiePropertyIrPropertyRecord position = FindProperty(
                bytes,
                storage,
                header,
                "$/layers/0/ks/p");
            Assert.That(position.IsStatic, Is.False);
            Assert.That(position.Kind, Is.EqualTo(LottiePropertyKind.Transform));
            Assert.That(position.ValueType, Is.EqualTo(LottiePropertyValueType.Float2));
            Assert.That(position.UsesSpatialTangents, Is.True);
            Assert.That(position.KeyframeCount, Is.EqualTo(3));

            uint cumulativeTime = 0;
            var cumulativeValue = int4.zero;
            float[] expectedTimes = { -1.5f, 2.25f, 10f };
            float2[] expectedValues = { new float2(0f, 0f), new float2(10f, 20f), new float2(20f, 5f) };
            float timeTolerance = position.TimeQuantum + 0.000001f;
            float2 valueTolerance = position.ValueQuantum.xy * 2f + 0.000001f;
            for (var localIndex = 0; localIndex < position.KeyframeCount; localIndex++)
            {
                LottiePropertyIrKeyframeRecord keyframe = LottiePropertyIr.ReadKeyframe(
                    storage,
                    header,
                    position.FirstKeyframe + localIndex);
                cumulativeTime += keyframe.TimeDelta;
                cumulativeValue += keyframe.ValueDelta;
                float decodedTime = LottiePropertyIr.DecodeTime(position, cumulativeTime);
                float2 decodedValue = LottiePropertyIr.DecodeValue(position, cumulativeValue).xy;
                Assert.That(decodedTime, Is.EqualTo(expectedTimes[localIndex]).Within(timeTolerance));
                Assert.That(decodedValue.x, Is.EqualTo(expectedValues[localIndex].x).Within(valueTolerance.x));
                Assert.That(decodedValue.y, Is.EqualTo(expectedValues[localIndex].y).Within(valueTolerance.y));
            }

            LottiePropertyIrKeyframeRecord first = LottiePropertyIr.ReadKeyframe(
                storage,
                header,
                position.FirstKeyframe);
            LottiePropertyIrKeyframeRecord second = LottiePropertyIr.ReadKeyframe(
                storage,
                header,
                position.FirstKeyframe + 1);
            LottiePropertyIrKeyframeRecord last = LottiePropertyIr.ReadKeyframe(
                storage,
                header,
                position.FirstKeyframe + 2);
            Assert.That(first.TimeDelta, Is.Zero);
            Assert.That(first.ValueDelta, Is.EqualTo(int4.zero));
            Assert.That(first.OutHandleX, Is.EqualTo(new float4(0.2f, 0.3f, 0.3f, 0.3f)));
            Assert.That(first.OutHandleY, Is.EqualTo(new float4(0.1f, 0.4f, 0.4f, 0.4f)));
            Assert.That(first.InHandleX, Is.EqualTo(new float4(0.7f, 0.8f, 0.8f, 0.8f)));
            Assert.That(first.InHandleY, Is.EqualTo(new float4(0.6f, 0.9f, 0.9f, 0.9f)));
            Assert.That(first.SpatialOut, Is.EqualTo(new float4(1f, 2f, 0f, 0f)));
            Assert.That(first.SpatialIn, Is.EqualTo(new float4(-1f, -2f, 0f, 0f)));
            Assert.That(first.HasSpatialOut, Is.True);
            Assert.That(first.HasSpatialIn, Is.True);
            Assert.That(second.Hold, Is.EqualTo(1));
            Assert.That(second.HasSpatialOut, Is.False);
            Assert.That(second.HasSpatialIn, Is.False);
            Assert.That(second.OutHandleX, Is.EqualTo(new float4(0.4f)));
            Assert.That(second.InHandleY, Is.EqualTo(new float4(0.7f)));
            Assert.That(last.OutHandleX, Is.EqualTo(new float4(1f / 3f)));
            Assert.That(last.OutHandleY, Is.EqualTo(new float4(1f / 3f)));
            Assert.That(last.InHandleX, Is.EqualTo(new float4(2f / 3f)));
            Assert.That(last.InHandleY, Is.EqualTo(new float4(2f / 3f)));

            LottiePropertyIrPropertyRecord opacity = FindProperty(
                bytes,
                storage,
                header,
                "$/layers/0/ks/o");
            LottiePropertyIrPropertyRecord color = FindProperty(
                bytes,
                storage,
                header,
                "$/layers/0/shapes/0/c");
            Assert.That(opacity.ValueType, Is.EqualTo(LottiePropertyValueType.Scalar));
            Assert.That(opacity.Kind, Is.EqualTo(LottiePropertyKind.Opacity));
            uint opacityTimeCode = 0;
            var opacityValueCode = int4.zero;
            for (var index = 0; index < opacity.KeyframeCount; index++)
            {
                LottiePropertyIrKeyframeRecord keyframe = LottiePropertyIr.ReadKeyframe(
                    storage,
                    header,
                    opacity.FirstKeyframe + index);
                opacityTimeCode += keyframe.TimeDelta;
                opacityValueCode += keyframe.ValueDelta;
            }
            Assert.That(
                LottiePropertyIr.DecodeValue(opacity, opacityValueCode).x,
                Is.EqualTo(50f).Within(opacity.ValueQuantum.x * 0.51f + 0.000001f));
            Assert.That(color.ValueType, Is.EqualTo(LottiePropertyValueType.Float4));
            Assert.That(color.Kind, Is.EqualTo(LottiePropertyKind.Color));
        }

        [TestCase("layer")]
        [TestCase("group")]
        [TestCase("repeater")]
        public void TransformAnchorsPreserveCurvedSpatialMotion(string owner)
        {
            const string anchor = @"{""a"":1,""k"":[
                {""t"":0,""s"":[0,0],""to"":[0,10],""ti"":[0,10]},
                {""t"":10,""s"":[20,0]}]}";
            string body;
            string pointer;
            switch (owner)
            {
                case "layer":
                    body = "\"ks\":{\"a\":" + anchor + "}";
                    pointer = "$/layers/0/ks/a";
                    break;
                case "group":
                    body = "\"shapes\":[{\"ty\":\"tr\",\"a\":" + anchor + "}]";
                    pointer = "$/layers/0/shapes/0/a";
                    break;
                default:
                    body = "\"shapes\":[{\"ty\":\"rp\",\"tr\":{\"a\":" + anchor +
                           ",\"so\":{\"a\":0,\"k\":25},\"eo\":{\"a\":0,\"k\":75}}}]";
                    pointer = "$/layers/0/shapes/0/tr/a";
                    break;
            }
            byte[] bytes = LottiePropertyIrWriter.WriteJson("{\"layers\":[{" + body + "}]}");
            Assert.That(
                LottiePropertyIr.TryReadHeader(bytes, out var header, out var error),
                Is.True,
                error);
            using var storage = new NativeArray<byte>(bytes, Allocator.Temp);
            int anchorIndex = FindPropertyIndex(bytes, storage, header, pointer);
            Assert.That(FindProperty(bytes, storage, header, pointer).UsesSpatialTangents, Is.True);
            AssertFloat4(
                LottiePropertyEvaluation.EvaluateProperty(storage, header, anchorIndex, 5f),
                new float4(10f, 7.5f, 0f, 0f),
                0.002f);

            if (owner == "repeater")
            {
                Assert.That(
                    FindProperty(bytes, storage, header, "$/layers/0/shapes/0/tr/so").ValueOrigin.x,
                    Is.EqualTo(25f));
                Assert.That(
                    FindProperty(bytes, storage, header, "$/layers/0/shapes/0/tr/eo").ValueOrigin.x,
                    Is.EqualTo(75f));
            }
        }

        [Test]
        public void ArbitraryShapeAnchorFieldsStillRejectSpatialTangents()
        {
            Assert.That(
                () => LottiePropertyIrWriter.WriteJson(@"
                { ""layers"": [{ ""shapes"": [{ ""ty"": ""rp"", ""custom"": {
                    ""a"": { ""a"": 1, ""k"": [
                        { ""t"": 0, ""s"": [0,0], ""to"": [1,2] },
                        { ""t"": 10, ""s"": [10,20] }
                    ] }
                } }] }] }"),
                Throws.TypeOf<FormatException>().With.Message.Contains("spatial tangents"));
        }

        [TestCase("gf")]
        [TestCase("gs")]
        public void GradientEndpointsPreserveSpatialTangents(string shapeType)
        {
            const string template = @"
            {
              ""layers"": [{
                ""shapes"": [{
                  ""ty"": ""$type"",
                  ""s"": { ""a"": 1, ""k"": [
                    { ""t"": 0, ""s"": [10, 20], ""to"": [1, 2], ""ti"": [-3, -4] },
                    { ""t"": 10, ""s"": [30, 40] }
                  ] },
                  ""e"": { ""a"": 1, ""k"": [
                    { ""t"": 0, ""s"": [50, 60], ""to"": [5, 6], ""ti"": [-7, -8] },
                    { ""t"": 10, ""s"": [70, 80] }
                  ] }
                }]
              }]
            }";
            byte[] bytes = LottiePropertyIrWriter.WriteJson(
                template.Replace("$type", shapeType));
            Assert.That(
                LottiePropertyIr.TryReadHeader(bytes, out var header, out var error),
                Is.True,
                error);

            using var storage = new NativeArray<byte>(bytes, Allocator.Temp);
            LottiePropertyIrPropertyRecord start = FindProperty(
                bytes,
                storage,
                header,
                "$/layers/0/shapes/0/s");
            LottiePropertyIrPropertyRecord end = FindProperty(
                bytes,
                storage,
                header,
                "$/layers/0/shapes/0/e");

            Assert.That(start.Kind, Is.EqualTo(LottiePropertyKind.Shape));
            Assert.That(start.ValueType, Is.EqualTo(LottiePropertyValueType.Float2));
            Assert.That(start.UsesSpatialTangents, Is.True);
            Assert.That(end.Kind, Is.EqualTo(LottiePropertyKind.Shape));
            Assert.That(end.ValueType, Is.EqualTo(LottiePropertyValueType.Float2));
            Assert.That(end.UsesSpatialTangents, Is.True);

            LottiePropertyIrKeyframeRecord startKeyframe = LottiePropertyIr.ReadKeyframe(
                storage,
                header,
                start.FirstKeyframe);
            LottiePropertyIrKeyframeRecord endKeyframe = LottiePropertyIr.ReadKeyframe(
                storage,
                header,
                end.FirstKeyframe);
            Assert.That(startKeyframe.HasSpatialOut, Is.True);
            Assert.That(startKeyframe.HasSpatialIn, Is.True);
            AssertFloat4(startKeyframe.SpatialOut, new float4(1f, 2f, 0f, 0f));
            AssertFloat4(startKeyframe.SpatialIn, new float4(-3f, -4f, 0f, 0f));
            Assert.That(endKeyframe.HasSpatialOut, Is.True);
            Assert.That(endKeyframe.HasSpatialIn, Is.True);
            AssertFloat4(endKeyframe.SpatialOut, new float4(5f, 6f, 0f, 0f));
            AssertFloat4(endKeyframe.SpatialIn, new float4(-7f, -8f, 0f, 0f));
        }

        [Test]
        public void PropertyIrScheduledAndDirectEvaluationMatchStaticHoldEasingSpatialAndEndpoints()
        {
            const string json = @"
            {
              ""layers"": [{
                ""ks"": {
                  ""a"": { ""a"": 0, ""k"": [3, 4] },
                  ""o"": { ""a"": 1, ""k"": [
                    { ""t"": 10, ""s"": [100], ""h"": 1 },
                    { ""t"": 20, ""s"": [25] }
                  ] },
                  ""p"": { ""a"": 1, ""k"": [
                    { ""t"": 10, ""s"": [0, 0],
                      ""o"": { ""x"": 0.33333334, ""y"": 0.33333334 },
                      ""i"": { ""x"": 0.6666667, ""y"": 0.6666667 },
                      ""to"": [10, 0], ""ti"": [-10, 0] },
                    { ""t"": 20, ""s"": [20, 10] }
                  ] },
                  ""r"": { ""a"": 1, ""k"": [
                    { ""t"": 10, ""s"": [0],
                      ""o"": { ""x"": 0.42, ""y"": 0 },
                      ""i"": { ""x"": 1, ""y"": 1 } },
                    { ""t"": 20, ""s"": [100] }
                  ] }
                }
              }]
            }";

            byte[] bytes = LottiePropertyIrWriter.WriteJson(json);
            Assert.That(
                LottiePropertyIr.TryReadHeader(bytes, out var header, out var error),
                Is.True,
                error);
            using var storage = new NativeArray<byte>(bytes, Allocator.TempJob);
            using var direct = new NativeArray<float4>(header.PropertyCount, Allocator.TempJob);
            using var scheduled = new NativeArray<float4>(header.PropertyCount, Allocator.TempJob);
            int anchorIndex = FindPropertyIndex(bytes, storage, header, "$/layers/0/ks/a");
            int opacityIndex = FindPropertyIndex(bytes, storage, header, "$/layers/0/ks/o");
            int positionIndex = FindPropertyIndex(bytes, storage, header, "$/layers/0/ks/p");
            int rotationIndex = FindPropertyIndex(bytes, storage, header, "$/layers/0/ks/r");
            var job = new LottieEvaluatePropertiesJob
            {
                Bytes = storage,
                Header = header,
                Output = direct
            };

            foreach (float frame in new[] { 5f, 10f, 15f, 19.999f, 20f, 25f })
            {
                job.Frame = frame;
                job.Output = direct;
                job.ExecuteSingleThreaded();
                var scheduledJob = job;
                scheduledJob.Output = scheduled;
                scheduledJob.Schedule(header.PropertyCount, 1).Complete();
                for (var propertyIndex = 0;
                     propertyIndex < header.PropertyCount;
                     propertyIndex++)
                {
                    AssertFloat4(scheduled[propertyIndex], direct[propertyIndex]);
                }

                AssertFloat4(direct[anchorIndex], new float4(3f, 4f, 0f, 0f));
                if (frame < 20f)
                    Assert.That(direct[opacityIndex].x, Is.EqualTo(100f).Within(0.001f));
                else
                    Assert.That(direct[opacityIndex].x, Is.EqualTo(25f).Within(0.001f));
            }

            job.Frame = 15f;
            job.Output = direct;
            job.ExecuteSingleThreaded();
            float easedRotation = 100f * LottieMath.CubicBezierEasing(
                0.5f,
                0.42f,
                0f,
                1f,
                1f);
            Assert.That(direct[rotationIndex].x, Is.EqualTo(easedRotation).Within(0.002f));
            Assert.That(direct[positionIndex].x, Is.EqualTo(10f).Within(0.002f));
            Assert.That(direct[positionIndex].y, Is.EqualTo(5f).Within(0.002f));

            job.Frame = 10f;
            job.ExecuteSingleThreaded();
            Assert.That(direct[rotationIndex].x, Is.EqualTo(0f).Within(0.001f));
            AssertFloat4(direct[positionIndex], new float4(0f, 0f, 0f, 0f), 0.001f);
            job.Frame = 20f;
            job.ExecuteSingleThreaded();
            Assert.That(direct[rotationIndex].x, Is.EqualTo(100f).Within(0.001f));
            AssertFloat4(direct[positionIndex], new float4(20f, 10f, 0f, 0f), 0.001f);
        }

        [Test]
        public void AbsoluteQuantizationKeepsErrorBoundedAcrossLongStreams()
        {
            const int keyframeCount = 257;
            var times = new float[keyframeCount];
            var values = new float[keyframeCount];
            times[0] = -10f;
            values[0] = -5f;
            for (var index = 1; index < keyframeCount; index++)
            {
                times[index] = times[index - 1] + (index % 2 == 0 ? 0.0078125f : 0.75f);
                values[index] = values[index - 1] + (index % 3 == 0 ? -0.125f : 1.25f);
            }

            byte[] bytes = LottiePropertyIrWriter.WriteJson(BuildScalarKeyframeJson(times, values));
            byte[] staticSchema = LottiePropertyIrWriter.WriteJson(
                "{\"layers\":[{\"ks\":{\"r\":{\"a\":0,\"k\":15}}}]}");
            Assert.That(
                LottiePropertyIr.ArePropertySchemasCompatible(
                    staticSchema,
                    bytes,
                    out var compatibilityError),
                Is.True,
                compatibilityError);
            byte[] incompatibleSchema = LottiePropertyIrWriter.WriteJson(
                "{\"layers\":[{\"ks\":{\"o\":{\"a\":0,\"k\":100}}}]}");
            Assert.That(
                LottiePropertyIr.ArePropertySchemasCompatible(
                    staticSchema,
                    incompatibleSchema,
                    out var incompatibilityError),
                Is.False);
            StringAssert.Contains("schema differs", incompatibilityError);
            byte[] incompatibleLayerMetadata = LottiePropertyIrWriter.WriteJson(
                "{\"layers\":[{\"ip\":1,\"ks\":{\"r\":{\"a\":0,\"k\":15}}}]} ");
            Assert.That(
                LottiePropertyIr.ArePropertySchemasCompatible(
                    staticSchema,
                    incompatibleLayerMetadata,
                    out var layerCompatibilityError),
                Is.False);
            StringAssert.Contains("layer 0", layerCompatibilityError);
            Assert.That(
                LottiePropertyIr.TryReadHeader(bytes, out var header, out var error),
                Is.True,
                error);
            using var storage = new NativeArray<byte>(bytes, Allocator.Temp);
            LottiePropertyIrPropertyRecord property = FindProperty(
                bytes,
                storage,
                header,
                "$/layers/0/ks/r");

            uint cumulativeTimeCode = 0;
            var cumulativeValueCode = int4.zero;
            for (var index = 0; index < keyframeCount; index++)
            {
                LottiePropertyIrKeyframeRecord keyframe = LottiePropertyIr.ReadKeyframe(
                    storage,
                    header,
                    property.FirstKeyframe + index);
                cumulativeTimeCode += keyframe.TimeDelta;
                cumulativeValueCode += keyframe.ValueDelta;
                Assert.That(
                    LottiePropertyIr.DecodeTime(property, cumulativeTimeCode),
                    Is.EqualTo(times[index]).Within(property.TimeQuantum * 0.51f + 0.00002f));
                Assert.That(
                    LottiePropertyIr.DecodeValue(property, cumulativeValueCode).x,
                    Is.EqualTo(values[index]).Within(property.ValueQuantum.x * 0.51f + 0.00005f));
            }
        }

        [Test]
        public void ThreeDimensionalTransformsPreserveZValuesAndSpatialTangents()
        {
            const string json = @"
            {
              ""layers"": [{
                ""ddd"": 1,
                ""ind"": 1,
                ""ty"": 4,
                ""ks"": {
                  ""a"": { ""a"": 0, ""k"": [1, 2, 3] },
                  ""p"": { ""a"": 1, ""k"": [
                    {
                      ""t"": 0,
                      ""s"": [0, 0, 0],
                      ""e"": [10, 20, 30],
                      ""to"": [1, 2, 3],
                      ""ti"": [-1, -2, -3]
                    },
                    { ""t"": 10, ""s"": [10, 20, 30] }
                  ] },
                  ""s"": { ""a"": 0, ""k"": [100, 100, 120] }
                }
              }]
            }";

            byte[] bytes = LottiePropertyIrWriter.WriteJson(json);
            Assert.That(
                LottiePropertyIr.TryReadHeader(bytes, out var header, out var error),
                Is.True,
                error);
            using var storage = new NativeArray<byte>(bytes, Allocator.Temp);
            LottiePropertyIrPropertyRecord anchor = FindProperty(
                bytes,
                storage,
                header,
                "$/layers/0/ks/a");
            LottiePropertyIrPropertyRecord position = FindProperty(
                bytes,
                storage,
                header,
                "$/layers/0/ks/p");
            LottiePropertyIrPropertyRecord scale = FindProperty(
                bytes,
                storage,
                header,
                "$/layers/0/ks/s");
            Assert.That(anchor.ValueType, Is.EqualTo(LottiePropertyValueType.Float3));
            Assert.That(position.ValueType, Is.EqualTo(LottiePropertyValueType.Float3));
            Assert.That(scale.ValueType, Is.EqualTo(LottiePropertyValueType.Float3));
            Assert.That(position.UsesSpatialTangents, Is.True);

            LottiePropertyIrKeyframeRecord first = LottiePropertyIr.ReadKeyframe(
                storage,
                header,
                position.FirstKeyframe);
            Assert.That(first.SpatialOut, Is.EqualTo(new float4(1f, 2f, 3f, 0f)));
            Assert.That(first.SpatialIn, Is.EqualTo(new float4(-1f, -2f, -3f, 0f)));

            int positionIndex = FindPropertyIndex(
                bytes,
                storage,
                header,
                "$/layers/0/ks/p");
            AssertFloat4(
                LottiePropertyEvaluation.EvaluateProperty(storage, header, positionIndex, 0f),
                new float4(0f, 0f, 0f, 0f),
                0.001f);
            AssertFloat4(
                LottiePropertyEvaluation.EvaluateProperty(storage, header, positionIndex, 10f),
                new float4(10f, 20f, 30f, 0f),
                0.001f);
        }

        [Test]
        public void ReaderRejectsStaleTruncatedCorruptPointerAndInvalidKeyframeData()
        {
            const string json = @"
            {
              ""layers"": [
                {
                  ""ks"": {
                    ""p"": {
                      ""a"": 1,
                      ""k"": [
                        { ""t"": 0, ""s"": [0, 0], ""e"": [1, 1] },
                        { ""t"": 1, ""s"": [1, 1] }
                      ]
                    }
                  }
                }
              ]
            }";
            byte[] valid = LottiePropertyIrWriter.WriteJson(json);
            Assert.That(LottiePropertyIr.TryReadHeader(valid, out var header, out _), Is.True);

            var stale = (byte[])valid.Clone();
            stale[4] = 0xff;
            Assert.That(LottiePropertyIr.TryReadHeader(stale, out _, out var versionError), Is.False);
            StringAssert.Contains("version", versionError);

            var truncated = new byte[valid.Length - 1];
            Buffer.BlockCopy(valid, 0, truncated, 0, truncated.Length);
            Assert.That(LottiePropertyIr.TryReadHeader(truncated, out _, out var lengthError), Is.False);
            StringAssert.Contains("length", lengthError);

            var invalidOffset = (byte[])valid.Clone();
            WriteInt32(invalidOffset, 36, LottiePropertyIr.HeaderSize);
            Assert.That(LottiePropertyIr.TryReadHeader(invalidOffset, out _, out var offsetError), Is.False);
            StringAssert.Contains("sections", offsetError);

            var invalidHash = (byte[])valid.Clone();
            invalidHash[header.PropertyTableOffset] ^= 0x01;
            Assert.That(LottiePropertyIr.TryReadHeader(invalidHash, out _, out var hashError), Is.False);
            StringAssert.Contains("property id hash", hashError);

            using var storage = new NativeArray<byte>(valid, Allocator.Temp);
            LottiePropertyIrPropertyRecord property = LottiePropertyIr.ReadProperty(storage, header, 0);
            var invalidUtf8 = (byte[])valid.Clone();
            invalidUtf8[property.JsonPointerOffset] = 0xff;
            Assert.That(LottiePropertyIr.TryReadHeader(invalidUtf8, out _, out var utf8Error), Is.False);
            StringAssert.Contains("UTF-8", utf8Error);

            var invalidFirstDelta = (byte[])valid.Clone();
            invalidFirstDelta[header.TimeDeltaDataOffset] = 1;
            Assert.That(LottiePropertyIr.TryReadHeader(invalidFirstDelta, out _, out var deltaError), Is.False);
            StringAssert.Contains("time delta", deltaError);

            var invalidFirstValueDelta = (byte[])valid.Clone();
            invalidFirstValueDelta[header.ValueDeltaDataOffset] = 1;
            Assert.That(
                LottiePropertyIr.TryReadHeader(
                    invalidFirstValueDelta,
                    out _,
                    out var firstValueDeltaError),
                Is.False);
            StringAssert.Contains("first value delta", firstValueDeltaError);

            var invalidFlags = (byte[])valid.Clone();
            invalidFlags[header.KeyframeFlagsDataOffset] = 0x80;
            Assert.That(LottiePropertyIr.TryReadHeader(invalidFlags, out _, out var flagsError), Is.False);
            StringAssert.Contains("flags", flagsError);

            byte[] zeroQuantum = LottiePropertyIrWriter.WriteJson(@"
            {
              ""layers"": [{
                ""ks"": { ""p"": { ""a"": 1, ""k"": [
                  { ""t"": 0, ""s"": [0, 5] },
                  { ""t"": 1, ""s"": [1, 5] }
                ] } }
              }]
            }");
            Assert.That(
                LottiePropertyIr.TryReadHeader(
                    zeroQuantum,
                    out var zeroQuantumHeader,
                    out _),
                Is.True);
            zeroQuantum[
                zeroQuantumHeader.ValueDeltaDataOffset +
                zeroQuantumHeader.ValueDeltaStride + 2] = 1;
            Assert.That(
                LottiePropertyIr.TryReadHeader(
                    zeroQuantum,
                    out _,
                    out var zeroQuantumError),
                Is.False);
            StringAssert.Contains("zero-quantum", zeroQuantumError);
        }

        [Test]
        public void WriterRejectsMalformedRecognizedAndAnimatedValues()
        {
            Assert.That(
                () => LottiePropertyIrWriter.WriteJson(@"
                {
                  ""layers"": [{
                    ""ks"": { ""p"": { ""a"": 1, ""k"": [
                      { ""t"": 2, ""s"": [0, 0] },
                      { ""t"": 1, ""s"": [1, 1] }
                    ] } }
                  }]
                }") ,
                Throws.TypeOf<FormatException>().With.Message.Contains("strictly increasing"));

            Assert.That(
                () => LottiePropertyIrWriter.WriteJson(@"
                {
                  ""layers"": [{
                    ""ks"": { ""p"": { ""a"": 1, ""k"": [
                      { ""t"": 0, ""s"": [0, 0] },
                      { ""t"": 1, ""s"": [1, 1, 1, 1] }
                    ] } }
                  }]
                }") ,
                Throws.TypeOf<FormatException>().With.Message.Contains("unsupported s value"));

            Assert.That(
                () => LottiePropertyIrWriter.WriteJson(@"
                {
                  ""layers"": [{
                    ""ks"": { ""o"": { ""a"": 1, ""k"": [
                      { ""t"": 0, ""s"": [100], ""to"": [1, 2] }
                    ] } }
                  }]
                }") ,
                Throws.TypeOf<FormatException>().With.Message.Contains("spatial tangents"));

            Assert.That(
                () => LottiePropertyIrWriter.WriteJson(@"
                {
                  ""layers"": [{
                    ""shapes"": [{ ""ty"": ""rc"", ""s"": { ""a"": 1, ""k"": [
                      { ""t"": 0, ""s"": [10, 20], ""to"": [1, 2] },
                      { ""t"": 1, ""s"": [20, 30] }
                    ] } }]
                  }]
                }"),
                Throws.TypeOf<FormatException>().With.Message.Contains("spatial tangents"));

            Assert.That(
                () => LottiePropertyIrWriter.WriteJson(@"
                { ""layers"": [{ ""ks"": { ""p"": { ""a"": 0 } } }] }") ,
                Throws.TypeOf<FormatException>().With.Message.Contains("not an animatable property object"));

            Assert.That(
                () => LottiePropertyIrWriter.WriteJson(
                    "{\"layers\":[{\"ty\":4,\"sr\":0,\"shapes\":[]}]}"),
                Throws.TypeOf<FormatException>().With.Message.Contains("invalid sr"));
            Assert.That(
                () => LottiePropertyIrWriter.WriteJson(
                    "{\"layers\":[{\"ty\":4,\"ip\":\"bad\",\"shapes\":[]}]}"),
                Throws.TypeOf<FormatException>().With.Message.Contains("invalid ip"));
            Assert.That(
                () => LottiePropertyIrWriter.WriteJson(
                    "{\"layers\":[{\"ty\":4,\"ip\":2,\"op\":1,\"shapes\":[]}]}"),
                Throws.TypeOf<FormatException>().With.Message.Contains("out point"));
            Assert.That(
                () => LottiePropertyIrWriter.WriteJson(
                    "{\"layers\":[{\"ty\":4,\"bm\":1.5,\"shapes\":[]}]}"),
                Throws.TypeOf<FormatException>().With.Message.Contains("invalid bm"));
            Assert.That(
                () => LottiePropertyIrWriter.WriteJson(
                    "{\"layers\":[{\"ty\":2,\"refId\":7}]}"),
                Throws.TypeOf<FormatException>().With.Message.Contains("non-string refId"));
        }

        [Test]
        public void PersistedRecordViewsRemainUnmanaged()
        {
            Assert.That(UnsafeUtility.IsUnmanaged<LottiePropertyIrHeader>(), Is.True);
            Assert.That(UnsafeUtility.IsUnmanaged<LottiePropertyIrCompositionRecord>(), Is.True);
            Assert.That(UnsafeUtility.IsUnmanaged<LottiePropertyIrLayerRecord>(), Is.True);
            Assert.That(UnsafeUtility.IsUnmanaged<LottiePropertyIrPropertyRecord>(), Is.True);
            Assert.That(UnsafeUtility.IsUnmanaged<LottiePropertyIrKeyframeRecord>(), Is.True);
            Assert.That(
                UnsafeUtility.SizeOf<LottiePropertyIrCompositionRecord>(),
                Is.EqualTo(LottiePropertyIr.CompositionRecordStride));
            Assert.That(
                UnsafeUtility.SizeOf<LottiePropertyIrLayerRecord>(),
                Is.EqualTo(LottiePropertyIr.LayerRecordStride));
        }

        private static Dictionary<string, LottiePropertyIrPropertyRecord> ReadProperties(
            byte[] bytes,
            NativeArray<byte> storage,
            in LottiePropertyIrHeader header)
        {
            var result = new Dictionary<string, LottiePropertyIrPropertyRecord>(StringComparer.Ordinal);
            for (var propertyIndex = 0; propertyIndex < header.PropertyCount; propertyIndex++)
            {
                LottiePropertyIrPropertyRecord property = LottiePropertyIr.ReadProperty(
                    storage,
                    header,
                    propertyIndex);
                string pointer = ReadString(bytes, property.JsonPointerOffset, property.JsonPointerLength);
                result.Add(pointer, property);
            }
            return result;
        }

        private static LottiePropertyIrPropertyRecord FindProperty(
            byte[] bytes,
            NativeArray<byte> storage,
            in LottiePropertyIrHeader header,
            string pointer)
        {
            Dictionary<string, LottiePropertyIrPropertyRecord> properties = ReadProperties(
                bytes,
                storage,
                header);
            Assert.That(properties, Does.ContainKey(pointer));
            return properties[pointer];
        }

        private static int FindPropertyIndex(
            byte[] bytes,
            NativeArray<byte> storage,
            in LottiePropertyIrHeader header,
            string pointer)
        {
            for (var propertyIndex = 0; propertyIndex < header.PropertyCount; propertyIndex++)
            {
                LottiePropertyIrPropertyRecord property = LottiePropertyIr.ReadProperty(
                    storage,
                    header,
                    propertyIndex);
                if (string.Equals(
                        ReadString(bytes, property.JsonPointerOffset, property.JsonPointerLength),
                        pointer,
                        StringComparison.Ordinal))
                {
                    return propertyIndex;
                }
            }
            Assert.Fail($"Property '{pointer}' was not written.");
            return -1;
        }

        private static void AssertFloat4(float4 actual, float4 expected, float tolerance = 0.00001f)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(tolerance));
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(tolerance));
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(tolerance));
            Assert.That(actual.w, Is.EqualTo(expected.w).Within(tolerance));
        }

        private static string ReadString(byte[] bytes, int offset, int length)
        {
            return Encoding.UTF8.GetString(bytes, offset, length);
        }

        private static string BuildScalarKeyframeJson(float[] times, float[] values)
        {
            var json = new StringBuilder("{\"layers\":[{\"ks\":{\"r\":{\"a\":1,\"k\":[");
            for (var index = 0; index < times.Length; index++)
            {
                if (index != 0)
                    json.Append(',');
                json.Append("{\"t\":")
                    .Append(times[index].ToString("R", CultureInfo.InvariantCulture))
                    .Append(",\"s\":[")
                    .Append(values[index].ToString("R", CultureInfo.InvariantCulture))
                    .Append("]}");
            }
            return json.Append("]}}}]}").ToString();
        }

        private static void WriteInt32(byte[] bytes, int offset, int value)
        {
            uint bits = unchecked((uint)value);
            bytes[offset] = (byte)bits;
            bytes[offset + 1] = (byte)(bits >> 8);
            bytes[offset + 2] = (byte)(bits >> 16);
            bytes[offset + 3] = (byte)(bits >> 24);
        }
    }
}
