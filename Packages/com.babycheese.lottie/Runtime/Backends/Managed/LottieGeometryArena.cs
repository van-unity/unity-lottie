using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie
{
    internal sealed class LottieGeometryArena : IDisposable
    {
        private NativeArray<byte> bytes;
        private NativeArray<byte> propertyBytes;
        private Mesh sharedFrameMesh;
        private Texture2D sharedGradientAtlas;
        private Dictionary<Material, Material> gradientMaterials;
        private LottieCanvasFrameMeshCache canvasFrameMeshes;
        private ushort canvasFrameMeshEligibility;
        private ushort renderDrivenEligibility;
        private bool hasRenderDrivenEligibility;
        private ushort sharedFrameMeshEligibility;
        private bool hasSharedFrameMeshEligibility;

        internal NativeArray<byte> Bytes => bytes;
        internal LottieBakedIrHeader Header { get; }
        internal int MorphDataOffset { get; }
        internal LottieMorphIrHeader MorphHeader { get; }
        internal bool HasMorphIr => MorphDataOffset < Header.TotalLength;
        internal bool HasSharedFrameMesh => sharedFrameMesh != null;
        internal int CachedCanvasFrameCount => canvasFrameMeshes?.CachedFrameCount ?? 0;
        internal int CachedCanvasFrameMeshCount => canvasFrameMeshes?.MeshCount ?? 0;
        internal NativeArray<byte> PropertyBytes => propertyBytes;
        internal LottiePropertyIrHeader PropertyHeader { get; }
        internal bool IsCreated => bytes.IsCreated;

        internal Mesh GetOrCreateSharedFrameMesh(string name)
        {
            return GetOrCreateSharedFrameMesh(name, 0);
        }

        internal Mesh GetOrCreateSharedFrameMesh(string name, ushort eligibility)
        {
            if (!bytes.IsCreated)
                throw new ObjectDisposedException(nameof(LottieGeometryArena));
            if (hasRenderDrivenEligibility && renderDrivenEligibility != eligibility)
            {
                throw new InvalidOperationException(
                    "Shared managed geometry requested an inconsistent render-driven eligibility mask.");
            }
            if (hasSharedFrameMeshEligibility && sharedFrameMeshEligibility != eligibility)
            {
                throw new InvalidOperationException(
                    "Shared managed geometry was already uploaded with a different render-driven eligibility mask.");
            }
            if (sharedFrameMesh == null)
            {
                sharedFrameMesh = LottieSharedFrameMeshBuilder.Build(
                    bytes,
                    Header,
                    name,
                    eligibility);
                sharedFrameMeshEligibility = eligibility;
                hasSharedFrameMeshEligibility = true;
            }
            else if (!hasSharedFrameMeshEligibility)
            {
                throw new InvalidOperationException(
                    "Shared managed geometry is missing its render-driven eligibility state.");
            }
            return sharedFrameMesh;
        }

        internal Texture2D GetOrCreateGradientAtlas(string name)
        {
            if (!bytes.IsCreated)
                throw new ObjectDisposedException(nameof(LottieGeometryArena));
            if (Header.GradientCount == 0)
                return null;
            if (sharedGradientAtlas == null)
                sharedGradientAtlas = CreateGradientAtlas(name);
            return sharedGradientAtlas;
        }

        internal Mesh[] GetOrCreateCanvasFrameMeshes(
            int frameIndex,
            ushort eligibility,
            string name,
            out int meshCount)
        {
            if (canvasFrameMeshes == null)
            {
                canvasFrameMeshes = new LottieCanvasFrameMeshCache(this, eligibility);
                canvasFrameMeshEligibility = eligibility;
            }
            else if (canvasFrameMeshEligibility != eligibility)
            {
                throw new InvalidOperationException(
                    "Canvas managed geometry requested an inconsistent render-driven eligibility mask.");
            }
            return canvasFrameMeshes.GetOrCreateFrame(frameIndex, name, out meshCount);
        }

        internal void ReleaseCanvasFrameMeshes(int frameIndex)
        {
            canvasFrameMeshes?.ReleaseFrame(frameIndex);
        }

        internal Material GetOrCreateGradientMaterial(Material source, string name)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            Texture2D atlas = GetOrCreateGradientAtlas(name);
            if (atlas == null)
                return source;

            gradientMaterials ??= new Dictionary<Material, Material>();
            if (gradientMaterials.TryGetValue(source, out Material existing) &&
                existing != null)
            {
                return existing;
            }

            var material = new Material(source)
            {
                name = $"{source.name} ({name})",
                hideFlags = HideFlags.DontSave,
                enableInstancing = source.enableInstancing
            };
            material.SetTexture("_LottieGradientAtlas", atlas);
            gradientMaterials[source] = material;
            return material;
        }

        internal bool TryGetRenderDrivenEligibility(out ushort eligibility)
        {
            eligibility = renderDrivenEligibility;
            return hasRenderDrivenEligibility;
        }

        internal void CacheRenderDrivenEligibility(ushort eligibility)
        {
            if (hasSharedFrameMeshEligibility && sharedFrameMeshEligibility != eligibility)
            {
                throw new InvalidOperationException(
                    "Shared managed geometry was uploaded before render-driven eligibility was finalized.");
            }
            if (hasRenderDrivenEligibility)
            {
                if (renderDrivenEligibility != eligibility)
                {
                    throw new InvalidOperationException(
                        "Shared managed geometry produced inconsistent render-driven eligibility.");
                }
                return;
            }
            renderDrivenEligibility = eligibility;
            hasRenderDrivenEligibility = true;
        }

        internal LottieGeometryArena(byte[] source)
            : this(source, Array.Empty<byte>())
        {
        }

        internal LottieGeometryArena(byte[] source, byte[] propertySource)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            if (propertySource == null)
                throw new ArgumentNullException(nameof(propertySource));
            if (!LottieBakedIr.TryReadHeader(source, out var header, out string error))
                throw new FormatException(error);
            var propertyHeader = default(LottiePropertyIrHeader);
            if (propertySource.Length > 0 &&
                !LottiePropertyIr.TryReadHeader(propertySource, out propertyHeader, out error))
            {
                throw new FormatException(error);
            }

            try
            {
                bytes = new NativeArray<byte>(
                    source.Length,
                    Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
                bytes.CopyFrom(source);
                if (propertySource.Length > 0)
                {
                    propertyBytes = new NativeArray<byte>(
                        propertySource.Length,
                        Allocator.Persistent,
                        NativeArrayOptions.UninitializedMemory);
                    propertyBytes.CopyFrom(propertySource);
                }
                int morphDataOffset = LottieBakedIr.GetMorphDataOffset(bytes, in header);
                Header = header;
                MorphDataOffset = morphDataOffset;
                MorphHeader = morphDataOffset < header.TotalLength
                    ? LottieMorphIr.ReadHeader(bytes, morphDataOffset)
                    : default;
                PropertyHeader = propertyHeader;
            }
            catch
            {
                if (propertyBytes.IsCreated)
                    propertyBytes.Dispose();
                propertyBytes = default;
                if (bytes.IsCreated)
                    bytes.Dispose();
                bytes = default;
                throw;
            }
        }

        public void Dispose()
        {
            canvasFrameMeshes?.Dispose();
            canvasFrameMeshes = null;
            canvasFrameMeshEligibility = 0;
            if (gradientMaterials != null)
            {
                foreach (Material material in gradientMaterials.Values)
                    DestroyUnityObject(material);
                gradientMaterials.Clear();
                gradientMaterials = null;
            }
            DestroyUnityObject(sharedGradientAtlas);
            sharedGradientAtlas = null;
            DestroyUnityObject(sharedFrameMesh);
            sharedFrameMesh = null;
            sharedFrameMeshEligibility = 0;
            hasSharedFrameMeshEligibility = false;
            renderDrivenEligibility = 0;
            hasRenderDrivenEligibility = false;
            if (propertyBytes.IsCreated)
                propertyBytes.Dispose();
            propertyBytes = default;
            if (bytes.IsCreated)
                bytes.Dispose();
            bytes = default;
        }

        private Texture2D CreateGradientAtlas(string name)
        {
            int maximumStops = Header.MaximumGradientStopCount;
            int width = checked(4 + maximumStops * 4);
            int height = Header.GradientCount;
            var pixels = new byte[checked(width * height * 4)];

            for (var gradientIndex = 0; gradientIndex < Header.GradientCount; gradientIndex++)
            {
                LottieBakedIrGradient gradient = LottieBakedIr.ReadGradient(
                    bytes,
                    Header,
                    gradientIndex);
                int rowOffset = gradientIndex * width * 4;
                WriteRawUInt(pixels, rowOffset, (uint)gradient.ColorStopCount);
                WriteRawUInt(pixels, rowOffset + 4, (uint)gradient.OpacityStopCount);
                WriteRawUInt(pixels, rowOffset + 8, math.asuint(gradient.FocalPoint.x));
                WriteRawUInt(pixels, rowOffset + 12, math.asuint(gradient.FocalPoint.y));

                for (var stopIndex = 0; stopIndex < gradient.ColorStopCount; stopIndex++)
                {
                    int sourceOffset = Header.GradientDataOffset +
                                       gradient.ColorStopByteOffset +
                                       stopIndex * LottieBakedIr.GradientStopStride;
                    int pixelOffset = rowOffset + (4 + stopIndex * 2) * 4;
                    CopyEightBytes(bytes, sourceOffset, pixels, pixelOffset);
                }

                int opacityPixel = 4 + maximumStops * 2;
                for (var stopIndex = 0; stopIndex < gradient.OpacityStopCount; stopIndex++)
                {
                    int sourceOffset = Header.GradientDataOffset +
                                       gradient.OpacityStopByteOffset +
                                       stopIndex * LottieBakedIr.GradientStopStride;
                    int pixelOffset = rowOffset + (opacityPixel + stopIndex * 2) * 4;
                    CopyEightBytes(bytes, sourceOffset, pixels, pixelOffset);
                }
            }

            var texture = new Texture2D(
                width,
                height,
                TextureFormat.RGBA32,
                false,
                true)
            {
                name = string.IsNullOrEmpty(name) ? "Lottie Gradient Stops" : name,
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0
            };
            try
            {
                texture.LoadRawTextureData(pixels);
                texture.Apply(false, true);
                return texture;
            }
            catch
            {
                DestroyUnityObject(texture);
                throw;
            }
        }

        private static void CopyEightBytes(
            NativeArray<byte> source,
            int sourceOffset,
            byte[] destination,
            int destinationOffset)
        {
            for (var index = 0; index < LottieBakedIr.GradientStopStride; index++)
                destination[destinationOffset + index] = source[sourceOffset + index];
        }

        private static void WriteRawUInt(byte[] destination, int offset, uint value)
        {
            destination[offset] = (byte)value;
            destination[offset + 1] = (byte)(value >> 8);
            destination[offset + 2] = (byte)(value >> 16);
            destination[offset + 3] = (byte)(value >> 24);
        }

        private static void DestroyUnityObject(Object value)
        {
            if (value == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(value);
            else
                Object.DestroyImmediate(value);
        }
    }
}
