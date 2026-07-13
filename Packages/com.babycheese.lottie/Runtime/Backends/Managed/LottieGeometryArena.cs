using System;
using Unity.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie
{
    internal sealed class LottieGeometryArena : IDisposable
    {
        private NativeArray<byte> bytes;
        private NativeArray<byte> propertyBytes;
        private Mesh sharedFrameMesh;
        private ushort renderDrivenEligibility;
        private bool hasRenderDrivenEligibility;

        internal NativeArray<byte> Bytes => bytes;
        internal LottieBakedIrHeader Header { get; }
        internal NativeArray<byte> PropertyBytes => propertyBytes;
        internal LottiePropertyIrHeader PropertyHeader { get; }
        internal bool IsCreated => bytes.IsCreated;

        internal Mesh GetOrCreateSharedFrameMesh(string name)
        {
            if (!bytes.IsCreated)
                throw new ObjectDisposedException(nameof(LottieGeometryArena));
            if (sharedFrameMesh == null)
                sharedFrameMesh = LottieSharedFrameMeshBuilder.Build(bytes, Header, name);
            return sharedFrameMesh;
        }

        internal bool TryGetRenderDrivenEligibility(out ushort eligibility)
        {
            eligibility = renderDrivenEligibility;
            return hasRenderDrivenEligibility;
        }

        internal void CacheRenderDrivenEligibility(ushort eligibility)
        {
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
                Header = header;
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
            DestroyUnityObject(sharedFrameMesh);
            sharedFrameMesh = null;
            renderDrivenEligibility = 0;
            hasRenderDrivenEligibility = false;
            if (propertyBytes.IsCreated)
                propertyBytes.Dispose();
            propertyBytes = default;
            if (bytes.IsCreated)
                bytes.Dispose();
            bytes = default;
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
