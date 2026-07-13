using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Mathematics;

namespace BabyCheese.Lottie
{
    internal enum LottiePropertyKind : byte
    {
        Transform = 1,
        Color = 2,
        Opacity = 3,
        Shape = 4
    }

    internal enum LottiePropertyValueType : byte
    {
        Scalar = 1,
        Float2 = 2,
        Float3 = 3,
        Float4 = 4
    }

    [Flags]
    internal enum LottiePropertyRecordFlags : ushort
    {
        None = 0,
        Static = 1 << 0,
        SpatialTangents = 1 << 1
    }

    [Flags]
    internal enum LottiePropertyKeyframeFlags : byte
    {
        None = 0,
        Hold = 1 << 0,
        SpatialOutPresent = 1 << 1,
        SpatialInPresent = 1 << 2
    }

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct LottiePropertyIrHeader
    {
        internal readonly uint Magic;
        internal readonly int Version;
        internal readonly int HeaderSize;
        internal readonly int CompositionCount;
        internal readonly int LayerCount;
        internal readonly int PropertyCount;
        internal readonly int KeyframeCount;
        internal readonly int StringByteCount;
        internal readonly int CompositionTableOffset;
        internal readonly int LayerTableOffset;
        internal readonly int PropertyTableOffset;
        internal readonly int TimeDeltaDataOffset;
        internal readonly int KeyframeFlagsDataOffset;
        internal readonly int ValueDeltaDataOffset;
        internal readonly int OutHandleXDataOffset;
        internal readonly int OutHandleYDataOffset;
        internal readonly int InHandleXDataOffset;
        internal readonly int InHandleYDataOffset;
        internal readonly int SpatialOutDataOffset;
        internal readonly int SpatialInDataOffset;
        internal readonly int StringDataOffset;
        internal readonly int CompositionRecordStride;
        internal readonly int LayerRecordStride;
        internal readonly int PropertyRecordStride;
        internal readonly int TimeDeltaStride;
        internal readonly int KeyframeFlagsStride;
        internal readonly int ValueDeltaStride;
        internal readonly int HandleStride;
        internal readonly int SpatialTangentStride;
        internal readonly int TotalLength;
        internal readonly int Reserved0;
        internal readonly int Reserved1;

        internal LottiePropertyIrHeader(
            uint magic,
            int version,
            int headerSize,
            int compositionCount,
            int layerCount,
            int propertyCount,
            int keyframeCount,
            int stringByteCount,
            int compositionTableOffset,
            int layerTableOffset,
            int propertyTableOffset,
            int timeDeltaDataOffset,
            int keyframeFlagsDataOffset,
            int valueDeltaDataOffset,
            int outHandleXDataOffset,
            int outHandleYDataOffset,
            int inHandleXDataOffset,
            int inHandleYDataOffset,
            int spatialOutDataOffset,
            int spatialInDataOffset,
            int stringDataOffset,
            int compositionRecordStride,
            int layerRecordStride,
            int propertyRecordStride,
            int timeDeltaStride,
            int keyframeFlagsStride,
            int valueDeltaStride,
            int handleStride,
            int spatialTangentStride,
            int totalLength,
            int reserved0,
            int reserved1)
        {
            Magic = magic;
            Version = version;
            HeaderSize = headerSize;
            CompositionCount = compositionCount;
            LayerCount = layerCount;
            PropertyCount = propertyCount;
            KeyframeCount = keyframeCount;
            StringByteCount = stringByteCount;
            CompositionTableOffset = compositionTableOffset;
            LayerTableOffset = layerTableOffset;
            PropertyTableOffset = propertyTableOffset;
            TimeDeltaDataOffset = timeDeltaDataOffset;
            KeyframeFlagsDataOffset = keyframeFlagsDataOffset;
            ValueDeltaDataOffset = valueDeltaDataOffset;
            OutHandleXDataOffset = outHandleXDataOffset;
            OutHandleYDataOffset = outHandleYDataOffset;
            InHandleXDataOffset = inHandleXDataOffset;
            InHandleYDataOffset = inHandleYDataOffset;
            SpatialOutDataOffset = spatialOutDataOffset;
            SpatialInDataOffset = spatialInDataOffset;
            StringDataOffset = stringDataOffset;
            CompositionRecordStride = compositionRecordStride;
            LayerRecordStride = layerRecordStride;
            PropertyRecordStride = propertyRecordStride;
            TimeDeltaStride = timeDeltaStride;
            KeyframeFlagsStride = keyframeFlagsStride;
            ValueDeltaStride = valueDeltaStride;
            HandleStride = handleStride;
            SpatialTangentStride = spatialTangentStride;
            TotalLength = totalLength;
            Reserved0 = reserved0;
            Reserved1 = reserved1;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct LottiePropertyIrCompositionRecord
    {
        internal readonly int SourceAssetIndex;
        internal readonly int FirstLayer;
        internal readonly int LayerCount;
        internal readonly int JsonPointerOffset;
        internal readonly int JsonPointerLength;
        internal readonly int IdOffset;
        internal readonly int IdLength;
        internal readonly RenderPath RenderPath;

        internal LottiePropertyIrCompositionRecord(
            int sourceAssetIndex,
            int firstLayer,
            int layerCount,
            int jsonPointerOffset,
            int jsonPointerLength,
            int idOffset,
            int idLength,
            RenderPath renderPath)
        {
            SourceAssetIndex = sourceAssetIndex;
            FirstLayer = firstLayer;
            LayerCount = layerCount;
            JsonPointerOffset = jsonPointerOffset;
            JsonPointerLength = jsonPointerLength;
            IdOffset = idOffset;
            IdLength = idLength;
            RenderPath = renderPath;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct LottiePropertyIrLayerRecord
    {
        internal readonly int CompositionIndex;
        internal readonly int SourceArrayIndex;
        internal readonly int LayerId;
        internal readonly int ParentLayerId;
        internal readonly int LayerType;
        internal readonly int FirstProperty;
        internal readonly int PropertyCount;
        internal readonly int JsonPointerOffset;
        internal readonly int JsonPointerLength;
        internal readonly int NameOffset;
        internal readonly int NameLength;
        internal readonly int Reserved;
        internal readonly float InFrame;
        internal readonly float OutFrame;
        internal readonly float StartFrame;
        internal readonly float Stretch;
        internal readonly int BlendMode;
        internal readonly int TrackMatteType;
        internal readonly int TrackMatteProviderType;
        internal readonly int ParentLayerIndex;
        internal readonly int MatteProviderLayerIndex;
        internal readonly int MatteConsumerLayerIndex;
        internal readonly int ReferencedCompositionIndex;
        internal readonly RenderPath RenderPath;
        internal readonly int ReferencedAssetIdOffset;
        internal readonly int ReferencedAssetIdLength;

        internal LottiePropertyIrLayerRecord(
            int compositionIndex,
            int sourceArrayIndex,
            int layerId,
            int parentLayerId,
            int layerType,
            int firstProperty,
            int propertyCount,
            int jsonPointerOffset,
            int jsonPointerLength,
            int nameOffset,
            int nameLength,
            int reserved,
            float inFrame,
            float outFrame,
            float startFrame,
            float stretch,
            int blendMode,
            int trackMatteType,
            int trackMatteProviderType,
            int parentLayerIndex,
            int matteProviderLayerIndex,
            int matteConsumerLayerIndex,
            int referencedCompositionIndex,
            RenderPath renderPath,
            int referencedAssetIdOffset,
            int referencedAssetIdLength)
        {
            CompositionIndex = compositionIndex;
            SourceArrayIndex = sourceArrayIndex;
            LayerId = layerId;
            ParentLayerId = parentLayerId;
            LayerType = layerType;
            FirstProperty = firstProperty;
            PropertyCount = propertyCount;
            JsonPointerOffset = jsonPointerOffset;
            JsonPointerLength = jsonPointerLength;
            NameOffset = nameOffset;
            NameLength = nameLength;
            Reserved = reserved;
            InFrame = inFrame;
            OutFrame = outFrame;
            StartFrame = startFrame;
            Stretch = stretch;
            BlendMode = blendMode;
            TrackMatteType = trackMatteType;
            TrackMatteProviderType = trackMatteProviderType;
            ParentLayerIndex = parentLayerIndex;
            MatteProviderLayerIndex = matteProviderLayerIndex;
            MatteConsumerLayerIndex = matteConsumerLayerIndex;
            ReferencedCompositionIndex = referencedCompositionIndex;
            RenderPath = renderPath;
            ReferencedAssetIdOffset = referencedAssetIdOffset;
            ReferencedAssetIdLength = referencedAssetIdLength;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct LottiePropertyIrPropertyRecord
    {
        internal readonly ulong PropertyId;
        internal readonly int JsonPointerOffset;
        internal readonly int JsonPointerLength;
        internal readonly int LayerIndex;
        internal readonly int FirstKeyframe;
        internal readonly int KeyframeCount;
        internal readonly LottiePropertyKind Kind;
        internal readonly LottiePropertyValueType ValueType;
        internal readonly LottiePropertyRecordFlags Flags;
        internal readonly float TimeOrigin;
        internal readonly float TimeQuantum;
        internal readonly float4 ValueOrigin;
        internal readonly float4 ValueQuantum;

        internal bool IsStatic => (Flags & LottiePropertyRecordFlags.Static) != 0;
        internal bool UsesSpatialTangents =>
            (Flags & LottiePropertyRecordFlags.SpatialTangents) != 0;

        internal LottiePropertyIrPropertyRecord(
            ulong propertyId,
            int jsonPointerOffset,
            int jsonPointerLength,
            int layerIndex,
            int firstKeyframe,
            int keyframeCount,
            LottiePropertyKind kind,
            LottiePropertyValueType valueType,
            LottiePropertyRecordFlags flags,
            float timeOrigin,
            float timeQuantum,
            float4 valueOrigin,
            float4 valueQuantum)
        {
            PropertyId = propertyId;
            JsonPointerOffset = jsonPointerOffset;
            JsonPointerLength = jsonPointerLength;
            LayerIndex = layerIndex;
            FirstKeyframe = firstKeyframe;
            KeyframeCount = keyframeCount;
            Kind = kind;
            ValueType = valueType;
            Flags = flags;
            TimeOrigin = timeOrigin;
            TimeQuantum = timeQuantum;
            ValueOrigin = valueOrigin;
            ValueQuantum = valueQuantum;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct LottiePropertyIrKeyframeRecord
    {
        internal readonly ushort TimeDelta;
        internal readonly LottiePropertyKeyframeFlags Flags;
        internal readonly int4 ValueDelta;
        internal readonly float4 OutHandleX;
        internal readonly float4 OutHandleY;
        internal readonly float4 InHandleX;
        internal readonly float4 InHandleY;
        internal readonly float4 SpatialOut;
        internal readonly float4 SpatialIn;

        internal byte Hold =>
            (Flags & LottiePropertyKeyframeFlags.Hold) != 0 ? (byte)1 : (byte)0;
        internal bool HasSpatialOut =>
            (Flags & LottiePropertyKeyframeFlags.SpatialOutPresent) != 0;
        internal bool HasSpatialIn =>
            (Flags & LottiePropertyKeyframeFlags.SpatialInPresent) != 0;

        internal LottiePropertyIrKeyframeRecord(
            ushort timeDelta,
            LottiePropertyKeyframeFlags flags,
            int4 valueDelta,
            float4 outHandleX,
            float4 outHandleY,
            float4 inHandleX,
            float4 inHandleY,
            float4 spatialOut,
            float4 spatialIn)
        {
            TimeDelta = timeDelta;
            Flags = flags;
            ValueDelta = valueDelta;
            OutHandleX = outHandleX;
            OutHandleY = outHandleY;
            InHandleX = inHandleX;
            InHandleY = inHandleY;
            SpatialOut = spatialOut;
            SpatialIn = spatialIn;
        }
    }

    internal static class LottiePropertyIr
    {
        // The little-endian byte sequence is "LPIR".
        internal const uint Magic = 0x5249504cu;
        internal const int CurrentVersion = 3;
        internal const int HeaderSize = 128;
        internal const int CompositionRecordStride = 32;
        internal const int LayerRecordStride = 104;
        internal const int PropertyRecordStride = 72;
        internal const int TimeDeltaStride = 2;
        internal const int KeyframeFlagsStride = 1;
        internal const int ValueDeltaStride = 8;
        internal const int HandleStride = 16;
        internal const int SpatialTangentStride = 16;

        private const ulong FnvOffsetBasis = 14695981039346656037ul;
        private const ulong FnvPrime = 1099511628211ul;

        internal static bool TryReadHeader(
            ReadOnlySpan<byte> bytes,
            out LottiePropertyIrHeader header,
            out string error)
        {
            header = default;
            if (bytes.Length < HeaderSize)
            {
                error = $"Lottie property IR is {bytes.Length} bytes; the header requires {HeaderSize}.";
                return false;
            }

            var candidate = new LottiePropertyIrHeader(
                ReadUInt32(bytes, 0),
                ReadInt32(bytes, 4),
                ReadInt32(bytes, 8),
                ReadInt32(bytes, 12),
                ReadInt32(bytes, 16),
                ReadInt32(bytes, 20),
                ReadInt32(bytes, 24),
                ReadInt32(bytes, 28),
                ReadInt32(bytes, 32),
                ReadInt32(bytes, 36),
                ReadInt32(bytes, 40),
                ReadInt32(bytes, 44),
                ReadInt32(bytes, 48),
                ReadInt32(bytes, 52),
                ReadInt32(bytes, 56),
                ReadInt32(bytes, 60),
                ReadInt32(bytes, 64),
                ReadInt32(bytes, 68),
                ReadInt32(bytes, 72),
                ReadInt32(bytes, 76),
                ReadInt32(bytes, 80),
                ReadInt32(bytes, 84),
                ReadInt32(bytes, 88),
                ReadInt32(bytes, 92),
                ReadInt32(bytes, 96),
                ReadInt32(bytes, 100),
                ReadInt32(bytes, 104),
                ReadInt32(bytes, 108),
                ReadInt32(bytes, 112),
                ReadInt32(bytes, 116),
                ReadInt32(bytes, 120),
                ReadInt32(bytes, 124));

            if (candidate.Magic != Magic)
            {
                error = $"Lottie property IR magic is 0x{candidate.Magic:x8}, expected 0x{Magic:x8}.";
                return false;
            }
            if (candidate.Version != CurrentVersion)
            {
                error = $"Lottie property IR version is {candidate.Version}, expected {CurrentVersion}.";
                return false;
            }
            if (candidate.HeaderSize != HeaderSize)
            {
                error = $"Lottie property IR header size is {candidate.HeaderSize}, expected {HeaderSize}.";
                return false;
            }
            if (candidate.CompositionRecordStride != CompositionRecordStride ||
                candidate.LayerRecordStride != LayerRecordStride ||
                candidate.PropertyRecordStride != PropertyRecordStride ||
                candidate.TimeDeltaStride != TimeDeltaStride ||
                candidate.KeyframeFlagsStride != KeyframeFlagsStride ||
                candidate.ValueDeltaStride != ValueDeltaStride ||
                candidate.HandleStride != HandleStride ||
                candidate.SpatialTangentStride != SpatialTangentStride)
            {
                error = $"Lottie property IR record strides do not match version {CurrentVersion}.";
                return false;
            }
            if (candidate.Reserved0 != 0 || candidate.Reserved1 != 0)
            {
                error = "Lottie property IR header contains non-zero reserved fields.";
                return false;
            }
            if (candidate.CompositionCount <= 0 ||
                candidate.LayerCount < 0 ||
                candidate.PropertyCount < 0 ||
                candidate.KeyframeCount < 0 ||
                candidate.StringByteCount < 0)
            {
                error = "Lottie property IR contains an invalid negative count or no root composition.";
                return false;
            }
            if (candidate.TotalLength != bytes.Length)
            {
                error = $"Lottie property IR length is {bytes.Length}, but its header declares " +
                        $"{candidate.TotalLength}.";
                return false;
            }

            long compositionEnd = HeaderSize +
                                  (long)candidate.CompositionCount * CompositionRecordStride;
            long layerEnd = compositionEnd + (long)candidate.LayerCount * LayerRecordStride;
            long propertyEnd = layerEnd + (long)candidate.PropertyCount * PropertyRecordStride;
            long timeDeltaEnd = propertyEnd +
                                (long)candidate.KeyframeCount * TimeDeltaStride;
            long keyframeFlagsEnd = timeDeltaEnd +
                                    (long)candidate.KeyframeCount * KeyframeFlagsStride;
            long valueDeltaOffset = Align(keyframeFlagsEnd, 2);
            long valueDeltaEnd = valueDeltaOffset +
                                 (long)candidate.KeyframeCount * ValueDeltaStride;
            long outHandleXOffset = Align(valueDeltaEnd, 16);
            long outHandleXEnd = outHandleXOffset +
                                 (long)candidate.KeyframeCount * HandleStride;
            long outHandleYEnd = outHandleXEnd +
                                 (long)candidate.KeyframeCount * HandleStride;
            long inHandleXEnd = outHandleYEnd +
                                (long)candidate.KeyframeCount * HandleStride;
            long inHandleYEnd = inHandleXEnd +
                                (long)candidate.KeyframeCount * HandleStride;
            long spatialOutEnd = inHandleYEnd +
                                 (long)candidate.KeyframeCount * SpatialTangentStride;
            long spatialInEnd = spatialOutEnd +
                                (long)candidate.KeyframeCount * SpatialTangentStride;
            long stringEnd = spatialInEnd + candidate.StringByteCount;
            if (candidate.CompositionTableOffset != HeaderSize ||
                candidate.LayerTableOffset != compositionEnd ||
                candidate.PropertyTableOffset != layerEnd ||
                candidate.TimeDeltaDataOffset != propertyEnd ||
                candidate.KeyframeFlagsDataOffset != timeDeltaEnd ||
                candidate.ValueDeltaDataOffset != valueDeltaOffset ||
                candidate.OutHandleXDataOffset != outHandleXOffset ||
                candidate.OutHandleYDataOffset != outHandleXEnd ||
                candidate.InHandleXDataOffset != outHandleYEnd ||
                candidate.InHandleYDataOffset != inHandleXEnd ||
                candidate.SpatialOutDataOffset != inHandleYEnd ||
                candidate.SpatialInDataOffset != spatialOutEnd ||
                candidate.StringDataOffset != spatialInEnd ||
                stringEnd != candidate.TotalLength ||
                stringEnd > int.MaxValue)
            {
                error = "Lottie property IR sections overlap, contain gaps, or are out of range.";
                return false;
            }
            if (!IsZero(
                    bytes,
                    (int)keyframeFlagsEnd,
                    (int)(valueDeltaOffset - keyframeFlagsEnd)) ||
                !IsZero(bytes, (int)valueDeltaEnd, (int)(outHandleXOffset - valueDeltaEnd)))
            {
                error = "Lottie property IR alignment padding is not zero-filled.";
                return false;
            }

            if (!ValidateRecords(bytes, candidate, out error))
                return false;

            header = candidate;
            error = string.Empty;
            return true;
        }

        internal static LottiePropertyIrCompositionRecord ReadComposition(
            NativeArray<byte> bytes,
            in LottiePropertyIrHeader header,
            int compositionIndex)
        {
            ValidateRead(bytes, header.TotalLength);
            if ((uint)compositionIndex >= (uint)header.CompositionCount)
                throw new ArgumentOutOfRangeException(nameof(compositionIndex));
            int offset = header.CompositionTableOffset +
                         compositionIndex * header.CompositionRecordStride;
            return ReadComposition(bytes, offset);
        }

        internal static LottiePropertyIrLayerRecord ReadLayer(
            NativeArray<byte> bytes,
            in LottiePropertyIrHeader header,
            int layerIndex)
        {
            ValidateRead(bytes, header.TotalLength);
            if ((uint)layerIndex >= (uint)header.LayerCount)
                throw new ArgumentOutOfRangeException(nameof(layerIndex));
            int offset = header.LayerTableOffset + layerIndex * header.LayerRecordStride;
            return ReadLayer(bytes, offset);
        }

        internal static LottiePropertyIrPropertyRecord ReadProperty(
            NativeArray<byte> bytes,
            in LottiePropertyIrHeader header,
            int propertyIndex)
        {
            ValidateRead(bytes, header.TotalLength);
            if ((uint)propertyIndex >= (uint)header.PropertyCount)
                throw new ArgumentOutOfRangeException(nameof(propertyIndex));
            return ReadPropertyUnchecked(bytes, header, propertyIndex);
        }

        internal static LottiePropertyIrKeyframeRecord ReadKeyframe(
            NativeArray<byte> bytes,
            in LottiePropertyIrHeader header,
            int keyframeIndex)
        {
            ValidateRead(bytes, header.TotalLength);
            if ((uint)keyframeIndex >= (uint)header.KeyframeCount)
                throw new ArgumentOutOfRangeException(nameof(keyframeIndex));
            return ReadKeyframeUnchecked(bytes, header, keyframeIndex);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float DecodeTime(
            in LottiePropertyIrPropertyRecord property,
            uint cumulativeTimeDelta)
        {
            return property.TimeOrigin + property.TimeQuantum * cumulativeTimeDelta;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float4 DecodeValue(
            in LottiePropertyIrPropertyRecord property,
            int4 cumulativeValueDelta)
        {
            return property.ValueOrigin +
                   property.ValueQuantum * new float4(cumulativeValueDelta);
        }

        internal static ulong ComputePropertyId(ReadOnlySpan<byte> utf8JsonPointer)
        {
            ulong hash = FnvOffsetBasis;
            for (var index = 0; index < utf8JsonPointer.Length; index++)
            {
                hash = AppendHash(hash, utf8JsonPointer[index]);
            }
            return hash;
        }

        internal static ulong ComputePropertyId(ReadOnlySpan<char> canonicalPath)
        {
            ulong hash = FnvOffsetBasis;
            for (var index = 0; index < canonicalPath.Length; index++)
            {
                uint scalar = canonicalPath[index];
                if (char.IsHighSurrogate(canonicalPath[index]))
                {
                    if (index + 1 >= canonicalPath.Length ||
                        !char.IsLowSurrogate(canonicalPath[index + 1]))
                    {
                        throw new ArgumentException(
                            "Canonical Lottie property path contains an unpaired UTF-16 surrogate.",
                            nameof(canonicalPath));
                    }
                    scalar = (uint)char.ConvertToUtf32(
                        canonicalPath[index],
                        canonicalPath[++index]);
                }
                else if (char.IsLowSurrogate(canonicalPath[index]))
                {
                    throw new ArgumentException(
                        "Canonical Lottie property path contains an unpaired UTF-16 surrogate.",
                        nameof(canonicalPath));
                }

                if (scalar <= 0x7fu)
                {
                    hash = AppendHash(hash, (byte)scalar);
                }
                else if (scalar <= 0x7ffu)
                {
                    hash = AppendHash(hash, (byte)(0xc0u | scalar >> 6));
                    hash = AppendHash(hash, (byte)(0x80u | scalar & 0x3fu));
                }
                else if (scalar <= 0xffffu)
                {
                    hash = AppendHash(hash, (byte)(0xe0u | scalar >> 12));
                    hash = AppendHash(hash, (byte)(0x80u | scalar >> 6 & 0x3fu));
                    hash = AppendHash(hash, (byte)(0x80u | scalar & 0x3fu));
                }
                else
                {
                    hash = AppendHash(hash, (byte)(0xf0u | scalar >> 18));
                    hash = AppendHash(hash, (byte)(0x80u | scalar >> 12 & 0x3fu));
                    hash = AppendHash(hash, (byte)(0x80u | scalar >> 6 & 0x3fu));
                    hash = AppendHash(hash, (byte)(0x80u | scalar & 0x3fu));
                }
            }
            return hash;
        }

        internal static bool ArePropertySchemasCompatible(
            ReadOnlySpan<byte> baseline,
            ReadOnlySpan<byte> candidate,
            out string error)
        {
            if (!TryReadHeader(baseline, out LottiePropertyIrHeader baselineHeader, out error))
            {
                error = $"Baseline Lottie property IR is invalid: {error}";
                return false;
            }
            if (!TryReadHeader(candidate, out LottiePropertyIrHeader candidateHeader, out error))
            {
                error = $"Candidate Lottie property IR is invalid: {error}";
                return false;
            }
            if (baselineHeader.CompositionCount != candidateHeader.CompositionCount ||
                baselineHeader.LayerCount != candidateHeader.LayerCount ||
                baselineHeader.PropertyCount != candidateHeader.PropertyCount)
            {
                error = "Lottie property IR schemas have different composition, layer, or property counts.";
                return false;
            }

            for (var compositionIndex = 0;
                 compositionIndex < baselineHeader.CompositionCount;
                 compositionIndex++)
            {
                LottiePropertyIrCompositionRecord baselineComposition = ReadComposition(
                    baseline,
                    baselineHeader.CompositionTableOffset +
                    compositionIndex * baselineHeader.CompositionRecordStride);
                LottiePropertyIrCompositionRecord candidateComposition = ReadComposition(
                    candidate,
                    candidateHeader.CompositionTableOffset +
                    compositionIndex * candidateHeader.CompositionRecordStride);
                if (baselineComposition.SourceAssetIndex != candidateComposition.SourceAssetIndex ||
                    baselineComposition.FirstLayer != candidateComposition.FirstLayer ||
                    baselineComposition.LayerCount != candidateComposition.LayerCount ||
                    baselineComposition.RenderPath != candidateComposition.RenderPath ||
                    !StringBytesEqual(
                        baseline,
                        baselineComposition.JsonPointerOffset,
                        baselineComposition.JsonPointerLength,
                        candidate,
                        candidateComposition.JsonPointerOffset,
                        candidateComposition.JsonPointerLength) ||
                    !StringBytesEqual(
                        baseline,
                        baselineComposition.IdOffset,
                        baselineComposition.IdLength,
                        candidate,
                        candidateComposition.IdOffset,
                        candidateComposition.IdLength))
                {
                    error = $"Lottie property IR schema differs at composition {compositionIndex}.";
                    return false;
                }
            }

            for (var layerIndex = 0;
                 layerIndex < baselineHeader.LayerCount;
                 layerIndex++)
            {
                LottiePropertyIrLayerRecord baselineLayer = ReadLayer(
                    baseline,
                    baselineHeader.LayerTableOffset +
                    layerIndex * baselineHeader.LayerRecordStride);
                LottiePropertyIrLayerRecord candidateLayer = ReadLayer(
                    candidate,
                    candidateHeader.LayerTableOffset +
                    layerIndex * candidateHeader.LayerRecordStride);
                if (baselineLayer.CompositionIndex != candidateLayer.CompositionIndex ||
                    baselineLayer.SourceArrayIndex != candidateLayer.SourceArrayIndex ||
                    baselineLayer.LayerId != candidateLayer.LayerId ||
                    baselineLayer.ParentLayerId != candidateLayer.ParentLayerId ||
                    baselineLayer.LayerType != candidateLayer.LayerType ||
                    baselineLayer.FirstProperty != candidateLayer.FirstProperty ||
                    baselineLayer.PropertyCount != candidateLayer.PropertyCount ||
                    SingleToUInt32(baselineLayer.InFrame) != SingleToUInt32(candidateLayer.InFrame) ||
                    SingleToUInt32(baselineLayer.OutFrame) != SingleToUInt32(candidateLayer.OutFrame) ||
                    SingleToUInt32(baselineLayer.StartFrame) != SingleToUInt32(candidateLayer.StartFrame) ||
                    SingleToUInt32(baselineLayer.Stretch) != SingleToUInt32(candidateLayer.Stretch) ||
                    baselineLayer.BlendMode != candidateLayer.BlendMode ||
                    baselineLayer.TrackMatteType != candidateLayer.TrackMatteType ||
                    baselineLayer.TrackMatteProviderType != candidateLayer.TrackMatteProviderType ||
                    baselineLayer.ParentLayerIndex != candidateLayer.ParentLayerIndex ||
                    baselineLayer.MatteProviderLayerIndex != candidateLayer.MatteProviderLayerIndex ||
                    baselineLayer.MatteConsumerLayerIndex != candidateLayer.MatteConsumerLayerIndex ||
                    baselineLayer.ReferencedCompositionIndex != candidateLayer.ReferencedCompositionIndex ||
                    baselineLayer.RenderPath != candidateLayer.RenderPath ||
                    !StringBytesEqual(
                        baseline,
                        baselineLayer.JsonPointerOffset,
                        baselineLayer.JsonPointerLength,
                        candidate,
                        candidateLayer.JsonPointerOffset,
                        candidateLayer.JsonPointerLength) ||
                    !StringBytesEqual(
                        baseline,
                        baselineLayer.ReferencedAssetIdOffset,
                        baselineLayer.ReferencedAssetIdLength,
                        candidate,
                        candidateLayer.ReferencedAssetIdOffset,
                        candidateLayer.ReferencedAssetIdLength))
                {
                    error = $"Lottie property IR schema differs at layer {layerIndex}.";
                    return false;
                }
            }

            for (var propertyIndex = 0;
                 propertyIndex < baselineHeader.PropertyCount;
                 propertyIndex++)
            {
                LottiePropertyIrPropertyRecord baselineProperty = ReadProperty(
                    baseline,
                    baselineHeader.PropertyTableOffset +
                    propertyIndex * baselineHeader.PropertyRecordStride);
                LottiePropertyIrPropertyRecord candidateProperty = ReadProperty(
                    candidate,
                    candidateHeader.PropertyTableOffset +
                    propertyIndex * candidateHeader.PropertyRecordStride);
                if (baselineProperty.PropertyId != candidateProperty.PropertyId ||
                    baselineProperty.Kind != candidateProperty.Kind ||
                    baselineProperty.ValueType != candidateProperty.ValueType ||
                    baselineProperty.JsonPointerLength != candidateProperty.JsonPointerLength ||
                    !baseline.Slice(
                            baselineProperty.JsonPointerOffset,
                            baselineProperty.JsonPointerLength)
                        .SequenceEqual(candidate.Slice(
                            candidateProperty.JsonPointerOffset,
                            candidateProperty.JsonPointerLength)))
                {
                    error = $"Lottie property IR schema differs at property {propertyIndex}.";
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }

        private static bool StringBytesEqual(
            ReadOnlySpan<byte> baseline,
            int baselineOffset,
            int baselineLength,
            ReadOnlySpan<byte> candidate,
            int candidateOffset,
            int candidateLength)
        {
            return baselineLength == candidateLength &&
                   baseline.Slice(baselineOffset, baselineLength).SequenceEqual(
                       candidate.Slice(candidateOffset, candidateLength));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static uint SingleToUInt32(float value)
        {
            return math.asuint(value);
        }

        private static bool ValidateRecords(
            ReadOnlySpan<byte> bytes,
            in LottiePropertyIrHeader header,
            out string error)
        {
            var expectedLayer = 0;
            var previousSourceAssetIndex = -1;
            ReadOnlySpan<byte> rootPointer = default;
            for (var compositionIndex = 0;
                 compositionIndex < header.CompositionCount;
                 compositionIndex++)
            {
                int offset = header.CompositionTableOffset +
                             compositionIndex * CompositionRecordStride;
                LottiePropertyIrCompositionRecord composition = ReadComposition(bytes, offset);
                if (composition.RenderPath is not (RenderPath.Mesh or RenderPath.Native))
                {
                    error = $"Lottie property IR composition {compositionIndex} has an invalid render path.";
                    return false;
                }
                if (composition.FirstLayer != expectedLayer || composition.LayerCount < 0 ||
                    (long)composition.FirstLayer + composition.LayerCount > header.LayerCount)
                {
                    error = $"Lottie property IR composition {compositionIndex} has an invalid layer range.";
                    return false;
                }
                if (!ValidateUtf8String(
                        bytes,
                        header,
                        composition.JsonPointerOffset,
                        composition.JsonPointerLength,
                        $"composition {compositionIndex} JSON pointer",
                        true,
                        out error) ||
                    !ValidateUtf8String(
                        bytes,
                        header,
                        composition.IdOffset,
                        composition.IdLength,
                        $"composition {compositionIndex} id",
                        true,
                        out error))
                {
                    return false;
                }
                if (compositionIndex == 0)
                {
                    rootPointer = bytes.Slice(
                        composition.JsonPointerOffset,
                        composition.JsonPointerLength);
                    if (composition.SourceAssetIndex != -1 ||
                        rootPointer.Length != 1 || rootPointer[0] != (byte)'$')
                    {
                        error = "Lottie property IR root composition metadata is invalid.";
                        return false;
                    }
                }
                else
                {
                    if (composition.SourceAssetIndex < 0 ||
                        composition.SourceAssetIndex <= previousSourceAssetIndex ||
                        !MatchesIndexedPointer(
                            bytes,
                            composition.JsonPointerOffset,
                            composition.JsonPointerLength,
                            rootPointer,
                            "assets",
                            composition.SourceAssetIndex))
                    {
                        error = $"Lottie property IR composition {compositionIndex} has invalid asset ownership.";
                        return false;
                    }
                    previousSourceAssetIndex = composition.SourceAssetIndex;
                }

                expectedLayer += composition.LayerCount;
            }
            if (expectedLayer != header.LayerCount)
            {
                error = "Lottie property IR composition ranges do not cover the layer table.";
                return false;
            }

            var expectedProperty = 0;
            for (var compositionIndex = 0;
                 compositionIndex < header.CompositionCount;
                 compositionIndex++)
            {
                LottiePropertyIrCompositionRecord composition = ReadComposition(
                    bytes,
                    header.CompositionTableOffset +
                    compositionIndex * CompositionRecordStride);
                ReadOnlySpan<byte> compositionPointer = bytes.Slice(
                    composition.JsonPointerOffset,
                    composition.JsonPointerLength);
                RenderPath expectedRenderPath = RenderPath.Mesh;
                for (var sourceLayerIndex = 0;
                     sourceLayerIndex < composition.LayerCount;
                     sourceLayerIndex++)
                {
                    int layerIndex = composition.FirstLayer + sourceLayerIndex;
                    LottiePropertyIrLayerRecord layer = ReadLayer(
                        bytes,
                        header.LayerTableOffset + layerIndex * LayerRecordStride);
                    if (layer.Reserved != 0 ||
                        layer.CompositionIndex != compositionIndex ||
                        layer.SourceArrayIndex != sourceLayerIndex ||
                        layer.LayerId < -1 ||
                        layer.ParentLayerId < -1 ||
                        layer.LayerType < -1 ||
                        layer.BlendMode < 0 ||
                        layer.TrackMatteType < 0 ||
                        layer.TrackMatteProviderType < 0 ||
                        layer.ParentLayerIndex < -1 ||
                        layer.MatteProviderLayerIndex < -1 ||
                        layer.MatteConsumerLayerIndex < -1 ||
                        layer.ReferencedCompositionIndex < -1 ||
                        layer.RenderPath is not (RenderPath.Mesh or RenderPath.Native))
                    {
                        error = $"Lottie property IR layer {layerIndex} has invalid owner metadata.";
                        return false;
                    }
                    if (float.IsNaN(layer.InFrame) || float.IsInfinity(layer.InFrame) ||
                        float.IsNaN(layer.OutFrame) || float.IsInfinity(layer.OutFrame) ||
                        float.IsNaN(layer.StartFrame) || float.IsInfinity(layer.StartFrame) ||
                        float.IsNaN(layer.Stretch) || float.IsInfinity(layer.Stretch) ||
                        layer.Stretch == 0f || layer.OutFrame < layer.InFrame)
                    {
                        error = $"Lottie property IR layer {layerIndex} has invalid timing metadata.";
                        return false;
                    }
                    if (layer.FirstProperty != expectedProperty || layer.PropertyCount < 0 ||
                        (long)layer.FirstProperty + layer.PropertyCount > header.PropertyCount)
                    {
                        error = $"Lottie property IR layer {layerIndex} has an invalid property range.";
                        return false;
                    }
                    if (!ValidateUtf8String(
                            bytes,
                            header,
                            layer.JsonPointerOffset,
                            layer.JsonPointerLength,
                            $"layer {layerIndex} JSON pointer",
                            false,
                            out error) ||
                        !ValidateUtf8String(
                            bytes,
                            header,
                            layer.NameOffset,
                            layer.NameLength,
                            $"layer {layerIndex} name",
                            true,
                            out error) ||
                        !ValidateUtf8String(
                            bytes,
                            header,
                            layer.ReferencedAssetIdOffset,
                            layer.ReferencedAssetIdLength,
                            $"layer {layerIndex} referenced asset id",
                            true,
                            out error))
                    {
                        return false;
                    }
                    if (!MatchesIndexedPointer(
                            bytes,
                            layer.JsonPointerOffset,
                            layer.JsonPointerLength,
                            compositionPointer,
                            "layers",
                            sourceLayerIndex))
                    {
                        error = $"Lottie property IR layer {layerIndex} JSON pointer does not match its owner.";
                        return false;
                    }

                    int expectedParentLayerIndex = FindFirstLayerWithId(
                        bytes,
                        header,
                        composition,
                        layer.ParentLayerId);
                    if (layer.ParentLayerIndex != expectedParentLayerIndex ||
                        layer.ParentLayerIndex == layerIndex)
                    {
                        error = $"Lottie property IR layer {layerIndex} has invalid parent linkage.";
                        return false;
                    }

                    int expectedReferencedCompositionIndex = layer.LayerType == 0
                        ? FindCompositionWithId(
                            bytes,
                            header,
                            layer.ReferencedAssetIdOffset,
                            layer.ReferencedAssetIdLength)
                        : -1;
                    if (layer.ReferencedCompositionIndex != expectedReferencedCompositionIndex)
                    {
                        error = $"Lottie property IR layer {layerIndex} has invalid precomposition linkage.";
                        return false;
                    }

                    int expectedMatteProviderLayerIndex = -1;
                    if (sourceLayerIndex > 0)
                    {
                        LottiePropertyIrLayerRecord previousLayer = ReadLayer(
                            bytes,
                            header.LayerTableOffset + (layerIndex - 1) * LayerRecordStride);
                        if (layer.TrackMatteType != 0 || previousLayer.TrackMatteProviderType != 0)
                            expectedMatteProviderLayerIndex = layerIndex - 1;
                    }

                    int expectedMatteConsumerLayerIndex = -1;
                    if (sourceLayerIndex + 1 < composition.LayerCount)
                    {
                        LottiePropertyIrLayerRecord nextLayer = ReadLayer(
                            bytes,
                            header.LayerTableOffset + (layerIndex + 1) * LayerRecordStride);
                        if (layer.TrackMatteProviderType != 0 || nextLayer.TrackMatteType != 0)
                            expectedMatteConsumerLayerIndex = layerIndex + 1;
                    }

                    if (layer.MatteProviderLayerIndex != expectedMatteProviderLayerIndex ||
                        layer.MatteConsumerLayerIndex != expectedMatteConsumerLayerIndex)
                    {
                        error = $"Lottie property IR layer {layerIndex} has invalid track-matte linkage.";
                        return false;
                    }

                    if (layer.RenderPath == RenderPath.Native)
                        expectedRenderPath = RenderPath.Native;

                    expectedProperty += layer.PropertyCount;
                }
                if (composition.RenderPath != expectedRenderPath)
                {
                    error = $"Lottie property IR composition {compositionIndex} has an inconsistent render path.";
                    return false;
                }
            }
            if (expectedProperty != header.PropertyCount)
            {
                error = "Lottie property IR layer ranges do not cover the property table.";
                return false;
            }

            var expectedKeyframe = 0;
            for (var layerIndex = 0; layerIndex < header.LayerCount; layerIndex++)
            {
                LottiePropertyIrLayerRecord layer = ReadLayer(
                    bytes,
                    header.LayerTableOffset + layerIndex * LayerRecordStride);
                ReadOnlySpan<byte> layerPointer = bytes.Slice(
                    layer.JsonPointerOffset,
                    layer.JsonPointerLength);
                var previousPointerOffset = 0;
                var previousPointerLength = 0;
                for (var propertyInLayer = 0;
                     propertyInLayer < layer.PropertyCount;
                     propertyInLayer++)
                {
                    int propertyIndex = layer.FirstProperty + propertyInLayer;
                    LottiePropertyIrPropertyRecord property = ReadProperty(
                        bytes,
                        header.PropertyTableOffset + propertyIndex * PropertyRecordStride);
                    if (property.LayerIndex != layerIndex)
                    {
                        error = $"Lottie property IR property {propertyIndex} belongs to the wrong layer.";
                        return false;
                    }
                    if (!ValidateUtf8String(
                            bytes,
                            header,
                            property.JsonPointerOffset,
                            property.JsonPointerLength,
                            $"property {propertyIndex} JSON pointer",
                            false,
                            out error))
                    {
                        return false;
                    }
                    ReadOnlySpan<byte> propertyPointer = bytes.Slice(
                        property.JsonPointerOffset,
                        property.JsonPointerLength);
                    if (!IsDescendantPointer(propertyPointer, layerPointer))
                    {
                        error = $"Lottie property IR property {propertyIndex} is outside its layer JSON pointer.";
                        return false;
                    }
                    if (propertyInLayer > 0 && CompareUtf8(
                            bytes.Slice(previousPointerOffset, previousPointerLength),
                            propertyPointer) >= 0)
                    {
                        error = $"Lottie property IR layer {layerIndex} property pointers are not unique and sorted.";
                        return false;
                    }
                    if (property.PropertyId != ComputePropertyId(propertyPointer))
                    {
                        error = $"Lottie property IR property {propertyIndex} has an invalid property id hash.";
                        return false;
                    }
                    if (!ValidateProperty(
                            bytes,
                            header,
                            property,
                            propertyIndex,
                            ref expectedKeyframe,
                            out error))
                    {
                        return false;
                    }

                    previousPointerOffset = property.JsonPointerOffset;
                    previousPointerLength = property.JsonPointerLength;
                }
            }
            if (expectedKeyframe != header.KeyframeCount)
            {
                error = "Lottie property IR property ranges do not cover the keyframe table.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private static int FindFirstLayerWithId(
            ReadOnlySpan<byte> bytes,
            in LottiePropertyIrHeader header,
            in LottiePropertyIrCompositionRecord composition,
            int layerId)
        {
            if (layerId < 0)
                return -1;
            int end = composition.FirstLayer + composition.LayerCount;
            for (int layerIndex = composition.FirstLayer; layerIndex < end; layerIndex++)
            {
                LottiePropertyIrLayerRecord candidate = ReadLayer(
                    bytes,
                    header.LayerTableOffset + layerIndex * LayerRecordStride);
                if (candidate.LayerId == layerId)
                    return layerIndex;
            }
            return -1;
        }

        private static int FindCompositionWithId(
            ReadOnlySpan<byte> bytes,
            in LottiePropertyIrHeader header,
            int idOffset,
            int idLength)
        {
            if (idLength == 0)
                return -1;
            ReadOnlySpan<byte> id = bytes.Slice(idOffset, idLength);
            for (var compositionIndex = 1;
                 compositionIndex < header.CompositionCount;
                 compositionIndex++)
            {
                LottiePropertyIrCompositionRecord composition = ReadComposition(
                    bytes,
                    header.CompositionTableOffset +
                    compositionIndex * CompositionRecordStride);
                if (composition.IdLength == idLength &&
                    bytes.Slice(composition.IdOffset, composition.IdLength).SequenceEqual(id))
                {
                    return compositionIndex;
                }
            }
            return -1;
        }

        private static bool ValidateProperty(
            ReadOnlySpan<byte> bytes,
            in LottiePropertyIrHeader header,
            in LottiePropertyIrPropertyRecord property,
            int propertyIndex,
            ref int expectedKeyframe,
            out string error)
        {
            if (!IsKnownKind(property.Kind) || !IsKnownValueType(property.ValueType))
            {
                error = $"Lottie property IR property {propertyIndex} has an unknown semantic kind or value type.";
                return false;
            }
            if (property.Kind == LottiePropertyKind.Color &&
                property.ValueType != LottiePropertyValueType.Float4 ||
                property.Kind == LottiePropertyKind.Opacity &&
                property.ValueType != LottiePropertyValueType.Scalar)
            {
                error = $"Lottie property IR property {propertyIndex} has a value type incompatible with its kind.";
                return false;
            }
            const LottiePropertyRecordFlags knownFlags =
                LottiePropertyRecordFlags.Static |
                LottiePropertyRecordFlags.SpatialTangents;
            if ((property.Flags & ~knownFlags) != 0)
            {
                error = $"Lottie property IR property {propertyIndex} has unknown flags.";
                return false;
            }
            if (property.UsesSpatialTangents &&
                property.ValueType is not (LottiePropertyValueType.Float2 or
                    LottiePropertyValueType.Float3))
            {
                error = $"Lottie property IR property {propertyIndex} attaches spatial tangents to a non-position vector.";
                return false;
            }

            int components = (int)property.ValueType;
            if (!ValidateVectorComponents(property.ValueOrigin, components, false) ||
                !ValidateVectorComponents(property.ValueQuantum, components, true))
            {
                error = $"Lottie property IR property {propertyIndex} has invalid value quantization metadata.";
                return false;
            }

            if (property.IsStatic)
            {
                if (property.FirstKeyframe != -1 || property.KeyframeCount != 0 ||
                    property.TimeOrigin != 0f || property.TimeQuantum != 0f ||
                    math.any(property.ValueQuantum != float4.zero) ||
                    property.UsesSpatialTangents)
                {
                    error = $"Lottie property IR static property {propertyIndex} contains animated metadata.";
                    return false;
                }
                error = string.Empty;
                return true;
            }

            if (property.FirstKeyframe != expectedKeyframe || property.KeyframeCount <= 0 ||
                (long)property.FirstKeyframe + property.KeyframeCount > header.KeyframeCount)
            {
                error = $"Lottie property IR animated property {propertyIndex} has an invalid keyframe range.";
                return false;
            }
            if (!IsFinite(property.TimeOrigin) || !IsFinite(property.TimeQuantum) ||
                property.TimeQuantum < 0f ||
                property.KeyframeCount == 1 && property.TimeQuantum != 0f ||
                property.KeyframeCount > 1 && property.TimeQuantum <= 0f)
            {
                error = $"Lottie property IR property {propertyIndex} has invalid time quantization metadata.";
                return false;
            }

            ulong cumulativeTime = 0;
            long cumulativeX = 0;
            long cumulativeY = 0;
            long cumulativeZ = 0;
            long cumulativeW = 0;
            var hasSpatialTangent = false;
            const LottiePropertyKeyframeFlags knownKeyframeFlags =
                LottiePropertyKeyframeFlags.Hold |
                LottiePropertyKeyframeFlags.SpatialOutPresent |
                LottiePropertyKeyframeFlags.SpatialInPresent;
            for (var localKeyframe = 0;
                 localKeyframe < property.KeyframeCount;
                 localKeyframe++)
            {
                int keyframeIndex = property.FirstKeyframe + localKeyframe;
                LottiePropertyIrKeyframeRecord keyframe = ReadKeyframe(
                    bytes,
                    header,
                    keyframeIndex);
                if ((keyframe.Flags & ~knownKeyframeFlags) != 0)
                {
                    error = $"Lottie property IR keyframe {keyframeIndex} has invalid flags.";
                    return false;
                }
                if (localKeyframe == 0 && keyframe.TimeDelta != 0 ||
                    localKeyframe > 0 && keyframe.TimeDelta == 0)
                {
                    error = $"Lottie property IR keyframe {keyframeIndex} has an invalid quantized time delta.";
                    return false;
                }
                cumulativeTime += keyframe.TimeDelta;
                if (cumulativeTime > uint.MaxValue ||
                    !IsFinite(DecodeTime(property, (uint)cumulativeTime)))
                {
                    error = $"Lottie property IR keyframe {keyframeIndex} overflows its decoded time.";
                    return false;
                }
                if (!ValidateDeltaComponents(keyframe.ValueDelta, components))
                {
                    error = $"Lottie property IR keyframe {keyframeIndex} has non-zero unused value lanes.";
                    return false;
                }
                if (localKeyframe == 0 && math.any(keyframe.ValueDelta != int4.zero))
                {
                    error = $"Lottie property IR keyframe {keyframeIndex} has a non-zero first value delta.";
                    return false;
                }
                for (var component = 0; component < components; component++)
                {
                    if (property.ValueQuantum[component] == 0f &&
                        keyframe.ValueDelta[component] != 0)
                    {
                        error = $"Lottie property IR keyframe {keyframeIndex} changes a zero-quantum value lane.";
                        return false;
                    }
                }

                cumulativeX += keyframe.ValueDelta.x;
                cumulativeY += keyframe.ValueDelta.y;
                cumulativeZ += keyframe.ValueDelta.z;
                cumulativeW += keyframe.ValueDelta.w;
                if (cumulativeX < int.MinValue || cumulativeX > int.MaxValue ||
                    cumulativeY < int.MinValue || cumulativeY > int.MaxValue ||
                    cumulativeZ < int.MinValue || cumulativeZ > int.MaxValue ||
                    cumulativeW < int.MinValue || cumulativeW > int.MaxValue)
                {
                    error = $"Lottie property IR keyframe {keyframeIndex} overflows its cumulative value delta.";
                    return false;
                }
                float4 decoded = DecodeValue(
                    property,
                    new int4(
                        (int)cumulativeX,
                        (int)cumulativeY,
                        (int)cumulativeZ,
                        (int)cumulativeW));
                if (!ValidateVectorComponents(decoded, components, false) ||
                    !IsFinite(keyframe.OutHandleX) ||
                    !IsFinite(keyframe.OutHandleY) ||
                    !IsFinite(keyframe.InHandleX) ||
                    !IsFinite(keyframe.InHandleY) ||
                    !IsFinite(keyframe.SpatialOut) ||
                    !IsFinite(keyframe.SpatialIn) ||
                    !ValidateVectorComponents(keyframe.SpatialOut, components, false) ||
                    !ValidateVectorComponents(keyframe.SpatialIn, components, false))
                {
                    error = $"Lottie property IR keyframe {keyframeIndex} contains non-finite decoded data.";
                    return false;
                }
                if (!keyframe.HasSpatialOut && math.any(keyframe.SpatialOut != float4.zero) ||
                    !keyframe.HasSpatialIn && math.any(keyframe.SpatialIn != float4.zero) ||
                    (keyframe.HasSpatialOut || keyframe.HasSpatialIn) &&
                    !property.UsesSpatialTangents)
                {
                    error = $"Lottie property IR keyframe {keyframeIndex} has inconsistent spatial flags.";
                    return false;
                }
                hasSpatialTangent |= keyframe.HasSpatialOut || keyframe.HasSpatialIn;
            }
            if (property.UsesSpatialTangents != hasSpatialTangent)
            {
                error = $"Lottie property IR property {propertyIndex} has inconsistent spatial metadata.";
                return false;
            }

            expectedKeyframe += property.KeyframeCount;
            error = string.Empty;
            return true;
        }

        private static bool ValidateUtf8String(
            ReadOnlySpan<byte> bytes,
            in LottiePropertyIrHeader header,
            int offset,
            int length,
            string label,
            bool allowEmptyPointer,
            out string error)
        {
            if (length < 0 || offset < header.StringDataOffset ||
                (long)offset + length > header.TotalLength)
            {
                error = $"Lottie property IR {label} is outside the string section.";
                return false;
            }
            ReadOnlySpan<byte> value = bytes.Slice(offset, length);
            if (!IsValidUtf8(value))
            {
                error = $"Lottie property IR {label} is not valid UTF-8.";
                return false;
            }
            if (label.IndexOf("JSON pointer", StringComparison.Ordinal) >= 0 &&
                !IsValidJsonPointer(value, allowEmptyPointer))
            {
                error = $"Lottie property IR {label} is not a valid escaped JSON pointer.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private static bool IsValidUtf8(ReadOnlySpan<byte> value)
        {
            var index = 0;
            while (index < value.Length)
            {
                byte first = value[index++];
                if (first <= 0x7f)
                    continue;
                if (first is >= 0xc2 and <= 0xdf)
                {
                    if (index >= value.Length || !IsContinuation(value[index++]))
                        return false;
                    continue;
                }
                if (first is >= 0xe0 and <= 0xef)
                {
                    if (index + 1 >= value.Length)
                        return false;
                    byte second = value[index++];
                    byte third = value[index++];
                    if (!IsContinuation(third) ||
                        first == 0xe0 && second is not (>= 0xa0 and <= 0xbf) ||
                        first == 0xed && second is not (>= 0x80 and <= 0x9f) ||
                        first != 0xe0 && first != 0xed && !IsContinuation(second))
                    {
                        return false;
                    }
                    continue;
                }
                if (first is >= 0xf0 and <= 0xf4)
                {
                    if (index + 2 >= value.Length)
                        return false;
                    byte second = value[index++];
                    byte third = value[index++];
                    byte fourth = value[index++];
                    if (!IsContinuation(third) || !IsContinuation(fourth) ||
                        first == 0xf0 && second is not (>= 0x90 and <= 0xbf) ||
                        first == 0xf4 && second is not (>= 0x80 and <= 0x8f) ||
                        first != 0xf0 && first != 0xf4 && !IsContinuation(second))
                    {
                        return false;
                    }
                    continue;
                }
                return false;
            }
            return true;
        }

        private static bool IsValidJsonPointer(ReadOnlySpan<byte> value, bool allowRoot)
        {
            if (value.Length == 1)
                return allowRoot && value[0] == (byte)'$';
            if (value.Length < 3 || value[0] != (byte)'$' || value[1] != (byte)'/')
                return false;
            for (var index = 1; index < value.Length; index++)
            {
                if (value[index] != (byte)'~')
                    continue;
                if (++index >= value.Length || value[index] != (byte)'0' && value[index] != (byte)'1')
                    return false;
            }
            return true;
        }

        private static bool MatchesIndexedPointer(
            ReadOnlySpan<byte> allBytes,
            int pointerOffset,
            int pointerLength,
            ReadOnlySpan<byte> parent,
            string arrayName,
            int index)
        {
            ReadOnlySpan<byte> pointer = allBytes.Slice(pointerOffset, pointerLength);
            if (pointer.Length <= parent.Length || !pointer.Slice(0, parent.Length).SequenceEqual(parent))
                return false;
            var cursor = parent.Length;
            if (pointer[cursor++] != (byte)'/')
                return false;
            for (var nameIndex = 0; nameIndex < arrayName.Length; nameIndex++)
            {
                if (cursor >= pointer.Length || pointer[cursor++] != (byte)arrayName[nameIndex])
                    return false;
            }
            if (cursor >= pointer.Length || pointer[cursor++] != (byte)'/')
                return false;
            Span<byte> digits = stackalloc byte[10];
            int digitCount = WriteDecimal(index, digits);
            return pointer.Length - cursor == digitCount &&
                   pointer.Slice(cursor).SequenceEqual(digits.Slice(0, digitCount));
        }

        private static int WriteDecimal(int value, Span<byte> destination)
        {
            var digits = 1;
            for (var remaining = value; remaining >= 10; remaining /= 10)
                digits++;
            var cursor = digits;
            do
            {
                destination[--cursor] = (byte)('0' + value % 10);
                value /= 10;
            }
            while (value != 0);
            return digits;
        }

        private static bool IsDescendantPointer(
            ReadOnlySpan<byte> pointer,
            ReadOnlySpan<byte> parent)
        {
            return pointer.Length > parent.Length &&
                   pointer.Slice(0, parent.Length).SequenceEqual(parent) &&
                   pointer[parent.Length] == (byte)'/';
        }

        private static int CompareUtf8(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
        {
            int common = Math.Min(left.Length, right.Length);
            for (var index = 0; index < common; index++)
            {
                int comparison = left[index].CompareTo(right[index]);
                if (comparison != 0)
                    return comparison;
            }
            return left.Length.CompareTo(right.Length);
        }

        private static bool IsKnownKind(LottiePropertyKind kind)
        {
            return kind is LottiePropertyKind.Transform or
                LottiePropertyKind.Color or
                LottiePropertyKind.Opacity or
                LottiePropertyKind.Shape;
        }

        private static bool IsKnownValueType(LottiePropertyValueType valueType)
        {
            return valueType is LottiePropertyValueType.Scalar or
                LottiePropertyValueType.Float2 or
                LottiePropertyValueType.Float3 or
                LottiePropertyValueType.Float4;
        }

        private static bool ValidateVectorComponents(float4 value, int components, bool nonNegative)
        {
            for (var component = 0; component < 4; component++)
            {
                float lane = value[component];
                if (component < components)
                {
                    if (!IsFinite(lane) || nonNegative && lane < 0f)
                        return false;
                }
                else if (lane != 0f)
                {
                    return false;
                }
            }
            return true;
        }

        private static bool ValidateDeltaComponents(int4 value, int components)
        {
            for (var component = components; component < 4; component++)
            {
                if (value[component] != 0)
                    return false;
            }
            return true;
        }

        private static long Align(long value, int alignment)
        {
            return (value + alignment - 1) / alignment * alignment;
        }

        private static bool IsZero(ReadOnlySpan<byte> bytes, int offset, int length)
        {
            for (var index = 0; index < length; index++)
            {
                if (bytes[offset + index] != 0)
                    return false;
            }
            return true;
        }

        private static bool IsContinuation(byte value)
        {
            return value is >= 0x80 and <= 0xbf;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong AppendHash(ulong hash, byte value)
        {
            return (hash ^ value) * FnvPrime;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(float2 value)
        {
            return IsFinite(value.x) && IsFinite(value.y);
        }

        private static bool IsFinite(float4 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) &&
                   IsFinite(value.z) && IsFinite(value.w);
        }

        private static void ValidateRead(NativeArray<byte> bytes, int totalLength)
        {
            if (!bytes.IsCreated)
                throw new InvalidOperationException("Lottie property IR storage is not created.");
            if (bytes.Length < totalLength)
                throw new FormatException("Lottie property IR storage is shorter than its validated header.");
        }

        private static LottiePropertyIrCompositionRecord ReadComposition(
            ReadOnlySpan<byte> bytes,
            int offset)
        {
            return new LottiePropertyIrCompositionRecord(
                ReadInt32(bytes, offset),
                ReadInt32(bytes, offset + 4),
                ReadInt32(bytes, offset + 8),
                ReadInt32(bytes, offset + 12),
                ReadInt32(bytes, offset + 16),
                ReadInt32(bytes, offset + 20),
                ReadInt32(bytes, offset + 24),
                (RenderPath)ReadInt32(bytes, offset + 28));
        }

        private static LottiePropertyIrCompositionRecord ReadComposition(
            NativeArray<byte> bytes,
            int offset)
        {
            return new LottiePropertyIrCompositionRecord(
                ReadInt32(bytes, offset),
                ReadInt32(bytes, offset + 4),
                ReadInt32(bytes, offset + 8),
                ReadInt32(bytes, offset + 12),
                ReadInt32(bytes, offset + 16),
                ReadInt32(bytes, offset + 20),
                ReadInt32(bytes, offset + 24),
                (RenderPath)ReadInt32(bytes, offset + 28));
        }

        private static LottiePropertyIrLayerRecord ReadLayer(ReadOnlySpan<byte> bytes, int offset)
        {
            return new LottiePropertyIrLayerRecord(
                ReadInt32(bytes, offset),
                ReadInt32(bytes, offset + 4),
                ReadInt32(bytes, offset + 8),
                ReadInt32(bytes, offset + 12),
                ReadInt32(bytes, offset + 16),
                ReadInt32(bytes, offset + 20),
                ReadInt32(bytes, offset + 24),
                ReadInt32(bytes, offset + 28),
                ReadInt32(bytes, offset + 32),
                ReadInt32(bytes, offset + 36),
                ReadInt32(bytes, offset + 40),
                ReadInt32(bytes, offset + 44),
                ReadSingle(bytes, offset + 48),
                ReadSingle(bytes, offset + 52),
                ReadSingle(bytes, offset + 56),
                ReadSingle(bytes, offset + 60),
                ReadInt32(bytes, offset + 64),
                ReadInt32(bytes, offset + 68),
                ReadInt32(bytes, offset + 72),
                ReadInt32(bytes, offset + 76),
                ReadInt32(bytes, offset + 80),
                ReadInt32(bytes, offset + 84),
                ReadInt32(bytes, offset + 88),
                (RenderPath)ReadInt32(bytes, offset + 92),
                ReadInt32(bytes, offset + 96),
                ReadInt32(bytes, offset + 100));
        }

        private static LottiePropertyIrLayerRecord ReadLayer(NativeArray<byte> bytes, int offset)
        {
            return new LottiePropertyIrLayerRecord(
                ReadInt32(bytes, offset),
                ReadInt32(bytes, offset + 4),
                ReadInt32(bytes, offset + 8),
                ReadInt32(bytes, offset + 12),
                ReadInt32(bytes, offset + 16),
                ReadInt32(bytes, offset + 20),
                ReadInt32(bytes, offset + 24),
                ReadInt32(bytes, offset + 28),
                ReadInt32(bytes, offset + 32),
                ReadInt32(bytes, offset + 36),
                ReadInt32(bytes, offset + 40),
                ReadInt32(bytes, offset + 44),
                ReadSingle(bytes, offset + 48),
                ReadSingle(bytes, offset + 52),
                ReadSingle(bytes, offset + 56),
                ReadSingle(bytes, offset + 60),
                ReadInt32(bytes, offset + 64),
                ReadInt32(bytes, offset + 68),
                ReadInt32(bytes, offset + 72),
                ReadInt32(bytes, offset + 76),
                ReadInt32(bytes, offset + 80),
                ReadInt32(bytes, offset + 84),
                ReadInt32(bytes, offset + 88),
                (RenderPath)ReadInt32(bytes, offset + 92),
                ReadInt32(bytes, offset + 96),
                ReadInt32(bytes, offset + 100));
        }

        private static LottiePropertyIrPropertyRecord ReadProperty(
            ReadOnlySpan<byte> bytes,
            int offset)
        {
            return new LottiePropertyIrPropertyRecord(
                ReadUInt64(bytes, offset),
                ReadInt32(bytes, offset + 8),
                ReadInt32(bytes, offset + 12),
                ReadInt32(bytes, offset + 16),
                ReadInt32(bytes, offset + 20),
                ReadInt32(bytes, offset + 24),
                (LottiePropertyKind)bytes[offset + 28],
                (LottiePropertyValueType)bytes[offset + 29],
                (LottiePropertyRecordFlags)ReadUInt16(bytes, offset + 30),
                ReadSingle(bytes, offset + 32),
                ReadSingle(bytes, offset + 36),
                ReadFloat4(bytes, offset + 40),
                ReadFloat4(bytes, offset + 56));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static LottiePropertyIrPropertyRecord ReadPropertyUnchecked(
            NativeArray<byte> bytes,
            in LottiePropertyIrHeader header,
            int propertyIndex)
        {
            int offset = header.PropertyTableOffset + propertyIndex * header.PropertyRecordStride;
            return ReadProperty(bytes, offset);
        }

        private static LottiePropertyIrPropertyRecord ReadProperty(
            NativeArray<byte> bytes,
            int offset)
        {
            return new LottiePropertyIrPropertyRecord(
                ReadUInt64(bytes, offset),
                ReadInt32(bytes, offset + 8),
                ReadInt32(bytes, offset + 12),
                ReadInt32(bytes, offset + 16),
                ReadInt32(bytes, offset + 20),
                ReadInt32(bytes, offset + 24),
                (LottiePropertyKind)bytes[offset + 28],
                (LottiePropertyValueType)bytes[offset + 29],
                (LottiePropertyRecordFlags)ReadUInt16(bytes, offset + 30),
                ReadSingle(bytes, offset + 32),
                ReadSingle(bytes, offset + 36),
                ReadFloat4(bytes, offset + 40),
                ReadFloat4(bytes, offset + 56));
        }

        private static LottiePropertyIrKeyframeRecord ReadKeyframe(
            ReadOnlySpan<byte> bytes,
            in LottiePropertyIrHeader header,
            int keyframeIndex)
        {
            int valueOffset = header.ValueDeltaDataOffset +
                              keyframeIndex * header.ValueDeltaStride;
            return new LottiePropertyIrKeyframeRecord(
                ReadUInt16(
                    bytes,
                    header.TimeDeltaDataOffset + keyframeIndex * header.TimeDeltaStride),
                (LottiePropertyKeyframeFlags)bytes[
                    header.KeyframeFlagsDataOffset +
                    keyframeIndex * header.KeyframeFlagsStride],
                new int4(
                    ReadInt16(bytes, valueOffset),
                    ReadInt16(bytes, valueOffset + 2),
                    ReadInt16(bytes, valueOffset + 4),
                    ReadInt16(bytes, valueOffset + 6)),
                ReadFloat4(
                    bytes,
                    header.OutHandleXDataOffset + keyframeIndex * header.HandleStride),
                ReadFloat4(
                    bytes,
                    header.OutHandleYDataOffset + keyframeIndex * header.HandleStride),
                ReadFloat4(
                    bytes,
                    header.InHandleXDataOffset + keyframeIndex * header.HandleStride),
                ReadFloat4(
                    bytes,
                    header.InHandleYDataOffset + keyframeIndex * header.HandleStride),
                ReadFloat4(
                    bytes,
                    header.SpatialOutDataOffset +
                    keyframeIndex * header.SpatialTangentStride),
                ReadFloat4(
                    bytes,
                    header.SpatialInDataOffset +
                    keyframeIndex * header.SpatialTangentStride));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static LottiePropertyIrKeyframeRecord ReadKeyframeUnchecked(
            NativeArray<byte> bytes,
            in LottiePropertyIrHeader header,
            int keyframeIndex)
        {
            int valueOffset = header.ValueDeltaDataOffset +
                              keyframeIndex * header.ValueDeltaStride;
            return new LottiePropertyIrKeyframeRecord(
                ReadUInt16(
                    bytes,
                    header.TimeDeltaDataOffset + keyframeIndex * header.TimeDeltaStride),
                (LottiePropertyKeyframeFlags)bytes[
                    header.KeyframeFlagsDataOffset +
                    keyframeIndex * header.KeyframeFlagsStride],
                new int4(
                    ReadInt16(bytes, valueOffset),
                    ReadInt16(bytes, valueOffset + 2),
                    ReadInt16(bytes, valueOffset + 4),
                    ReadInt16(bytes, valueOffset + 6)),
                ReadFloat4(
                    bytes,
                    header.OutHandleXDataOffset + keyframeIndex * header.HandleStride),
                ReadFloat4(
                    bytes,
                    header.OutHandleYDataOffset + keyframeIndex * header.HandleStride),
                ReadFloat4(
                    bytes,
                    header.InHandleXDataOffset + keyframeIndex * header.HandleStride),
                ReadFloat4(
                    bytes,
                    header.InHandleYDataOffset + keyframeIndex * header.HandleStride),
                ReadFloat4(
                    bytes,
                    header.SpatialOutDataOffset +
                    keyframeIndex * header.SpatialTangentStride),
                ReadFloat4(
                    bytes,
                    header.SpatialInDataOffset +
                    keyframeIndex * header.SpatialTangentStride));
        }

        private static float2 ReadFloat2(ReadOnlySpan<byte> bytes, int offset)
        {
            return new float2(ReadSingle(bytes, offset), ReadSingle(bytes, offset + 4));
        }

        private static float2 ReadFloat2(NativeArray<byte> bytes, int offset)
        {
            return new float2(ReadSingle(bytes, offset), ReadSingle(bytes, offset + 4));
        }

        private static float4 ReadFloat4(ReadOnlySpan<byte> bytes, int offset)
        {
            return new float4(
                ReadSingle(bytes, offset),
                ReadSingle(bytes, offset + 4),
                ReadSingle(bytes, offset + 8),
                ReadSingle(bytes, offset + 12));
        }

        private static float4 ReadFloat4(NativeArray<byte> bytes, int offset)
        {
            return new float4(
                ReadSingle(bytes, offset),
                ReadSingle(bytes, offset + 4),
                ReadSingle(bytes, offset + 8),
                ReadSingle(bytes, offset + 12));
        }

        private static short ReadInt16(ReadOnlySpan<byte> bytes, int offset)
        {
            return unchecked((short)ReadUInt16(bytes, offset));
        }

        private static short ReadInt16(NativeArray<byte> bytes, int offset)
        {
            return unchecked((short)ReadUInt16(bytes, offset));
        }

        private static ushort ReadUInt16(ReadOnlySpan<byte> bytes, int offset)
        {
            return (ushort)(bytes[offset] | bytes[offset + 1] << 8);
        }

        private static ushort ReadUInt16(NativeArray<byte> bytes, int offset)
        {
            return (ushort)(bytes[offset] | bytes[offset + 1] << 8);
        }

        private static int ReadInt32(ReadOnlySpan<byte> bytes, int offset)
        {
            return unchecked((int)ReadUInt32(bytes, offset));
        }

        private static int ReadInt32(NativeArray<byte> bytes, int offset)
        {
            return unchecked((int)ReadUInt32(bytes, offset));
        }

        private static uint ReadUInt32(ReadOnlySpan<byte> bytes, int offset)
        {
            return (uint)bytes[offset] |
                   (uint)bytes[offset + 1] << 8 |
                   (uint)bytes[offset + 2] << 16 |
                   (uint)bytes[offset + 3] << 24;
        }

        private static uint ReadUInt32(NativeArray<byte> bytes, int offset)
        {
            return (uint)bytes[offset] |
                   (uint)bytes[offset + 1] << 8 |
                   (uint)bytes[offset + 2] << 16 |
                   (uint)bytes[offset + 3] << 24;
        }

        private static ulong ReadUInt64(ReadOnlySpan<byte> bytes, int offset)
        {
            return ReadUInt32(bytes, offset) | (ulong)ReadUInt32(bytes, offset + 4) << 32;
        }

        private static ulong ReadUInt64(NativeArray<byte> bytes, int offset)
        {
            return ReadUInt32(bytes, offset) | (ulong)ReadUInt32(bytes, offset + 4) << 32;
        }

        private static float ReadSingle(ReadOnlySpan<byte> bytes, int offset)
        {
            return math.asfloat(ReadUInt32(bytes, offset));
        }

        private static float ReadSingle(NativeArray<byte> bytes, int offset)
        {
            return math.asfloat(ReadUInt32(bytes, offset));
        }
    }
}
